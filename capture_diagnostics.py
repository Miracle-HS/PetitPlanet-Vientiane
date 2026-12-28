"""Read-only capture diagnostics.

This module records system and process *counters* (commit, working set,
handles) and structured error context.  It never reads game memory contents;
the only address-space reads in the snapshot path remain the PSS clone reads
in snapshot.py.
"""
import ctypes
import errno
import json
import os
import platform
import re
import shutil
import subprocess
import sys
import time
from ctypes import wintypes as w

APP_VERSION = "v1.1.2-local.1"


def is_windows():
    return os.name == "nt"


def _now():
    now = time.time()
    return {"epoch": now, "local": time.strftime("%Y-%m-%dT%H:%M:%S%z")}


def _error_code(exc, fallback=None):
    """Keep the error namespace: Windows and CRT numbers overlap."""
    for attr in ("winerror", "errno"):
        value = getattr(exc, attr, None)
        if value:
            try:
                return int(value), attr == "errno"
            except (TypeError, ValueError):
                pass
    match = re.search(r'\b(WinError|Errno)\s+(\d+)\b', str(exc))
    if fallback is not None:
        try:
            code = int(fallback)
            return code, bool(match and match[1] == "Errno" and int(match[2]) == code)
        except (TypeError, ValueError):
            pass
    if match:
        return int(match[2]), match[1] == "Errno"
    return None, False


def legacy_kind(category):
    # Older callers only recognize these two specific errors and "other".
    return category if category in ("commit_limit", "permission") else "other"


def classify_error(exc, fallback_code=None, *, worker_stdout=""):
    """Return detailed category plus the legacy error_kind used by the API."""
    code, is_errno = _error_code(exc, fallback_code)
    text = str(exc or "")
    name = type(exc).__name__
    win_code = None if is_errno else code
    crt_code = code if is_errno else None
    # Legacy workers wrap some native errors as OSError(code, message).
    if code == 1455:
        category = "commit_limit"
    elif code == 1450:
        category = "system_resources"
    elif crt_code == errno.ENOSPC or win_code in (39, 112):
        category = "disk"
    elif crt_code == errno.EIO:
        category = "files"
    elif (win_code == 5 or crt_code in (errno.EACCES, errno.EPERM) or
          isinstance(exc, PermissionError) or "Access is denied" in text or "拒绝访问" in text):
        # Writing the output can also fail with access denied. Do not
        # recommend changing the game's permissions for a local file error.
        category = "files" if getattr(exc, "filename", None) else "permission"
    elif (win_code in (8, 14) or crt_code == errno.ENOMEM or
          isinstance(exc, MemoryError) or re.match(r"MemoryError(?::|$)", text)):
        category = "process_memory"
    elif "no EntityManagerCore candidate survived" in text:
        # Keep the raw trace in the log; surface the preceding terrain failure
        # only when it was reported by this same worker.
        terrain = next((line for line in worker_stdout.splitlines()
                        if line.startswith("terrain_probe_failed ")), "")
        if "no valid TGridCtrl" in terrain and _error_code(terrain)[0] == 299:
            category, code = "world_incomplete", 299
        else:
            category = "world_unavailable"
    elif "timed out" in text.lower() or "timeout" in name.lower():
        category = "timeout"
    elif "snapshot produced no state: player not ready" in text:
        category = "not_ready"
    elif "audit" in text.lower() or "schema" in text.lower() or "结构自检" in text:
        category = "audit"
    elif "PssCaptureSnapshot" in text:
        category = "snapshot"
    else:
        category = "other"
    return {"code": code, "category": category, "legacy_kind": legacy_kind(category)}


def _global_memory_status():
    try:
        class MEMORYSTATUSEX(ctypes.Structure):
            _fields_ = [
                ("dwLength", w.DWORD), ("dwMemoryLoad", w.DWORD),
                ("ullTotalPhys", ctypes.c_ulonglong),
                ("ullAvailPhys", ctypes.c_ulonglong),
                ("ullTotalPageFile", ctypes.c_ulonglong),
                ("ullAvailPageFile", ctypes.c_ulonglong),
                ("ullTotalVirtual", ctypes.c_ulonglong),
                ("ullAvailVirtual", ctypes.c_ulonglong),
                ("ullAvailExtendedVirtual", ctypes.c_ulonglong),
            ]
        m = MEMORYSTATUSEX()
        m.dwLength = ctypes.sizeof(MEMORYSTATUSEX)
        if not ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(m)):
            return {}
        return {
            "physical_total": int(m.ullTotalPhys),
            "physical_avail": int(m.ullAvailPhys),
            "commit_limit": int(m.ullTotalPageFile),
            "commit_avail": int(m.ullAvailPageFile),
            "memory_load_percent": int(m.dwMemoryLoad),
            "virtual_total": int(m.ullTotalVirtual),
            "virtual_avail": int(m.ullAvailVirtual),
        }
    except Exception as exc:
        return {"error": f"{type(exc).__name__}: {exc}"}


def _performance_info():
    try:
        class Performance(ctypes.Structure):
            _fields_ = [("cb", w.DWORD)] + [
                (n, ctypes.c_size_t) for n in (
                    "CommitTotal", "CommitLimit", "CommitPeak", "PhysicalTotal",
                    "PhysicalAvailable", "SystemCache", "KernelTotal",
                    "KernelPaged", "KernelNonpaged", "PageSize")
            ] + [(n, w.DWORD) for n in ("HandleCount", "ProcessCount", "ThreadCount")]
        api = ctypes.WinDLL("psapi", use_last_error=True)
        fn = api.GetPerformanceInfo
        fn.argtypes = [ctypes.POINTER(Performance), w.DWORD]
        fn.restype = w.BOOL
        p = Performance()
        p.cb = ctypes.sizeof(p)
        if not fn(ctypes.byref(p), p.cb):
            return {}
        page = int(p.PageSize)
        return {
            "commit_total": int(p.CommitTotal) * page,
            "commit_limit": int(p.CommitLimit) * page,
            "commit_avail": max(0, int(p.CommitLimit - p.CommitTotal)) * page,
            "commit_peak": int(p.CommitPeak) * page,
            "physical_total": int(p.PhysicalTotal) * page,
            "physical_avail": int(p.PhysicalAvailable) * page,
            "kernel_paged": int(p.KernelPaged) * page,
            "kernel_nonpaged": int(p.KernelNonpaged) * page,
            "system_handles": int(p.HandleCount),
            "process_count": int(p.ProcessCount),
            "thread_count": int(p.ThreadCount),
            "page_size": page,
        }
    except Exception as exc:
        return {"error": f"{type(exc).__name__}: {exc}"}


def process_memory(pid):
    """Query process memory counters only; does not read process contents."""
    if not pid or not is_windows():
        return {}
    kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
    psapi = ctypes.WinDLL("psapi", use_last_error=True)

    class PROCESS_MEMORY_COUNTERS_EX(ctypes.Structure):
        _fields_ = [
            ("cb", w.DWORD), ("PageFaultCount", w.DWORD),
            ("PeakWorkingSetSize", ctypes.c_size_t),
            ("WorkingSetSize", ctypes.c_size_t),
            ("QuotaPeakPagedPoolUsage", ctypes.c_size_t),
            ("QuotaPagedPoolUsage", ctypes.c_size_t),
            ("QuotaPeakNonPagedPoolUsage", ctypes.c_size_t),
            ("QuotaNonPagedPoolUsage", ctypes.c_size_t),
            ("PagefileUsage", ctypes.c_size_t),
            ("PeakPagefileUsage", ctypes.c_size_t),
            ("PrivateUsage", ctypes.c_size_t),
        ]

    kernel32.OpenProcess.argtypes = [w.DWORD, w.BOOL, w.DWORD]
    kernel32.OpenProcess.restype = w.HANDLE
    kernel32.CloseHandle.argtypes = [w.HANDLE]
    kernel32.CloseHandle.restype = w.BOOL
    kernel32.GetProcessHandleCount.argtypes = [w.HANDLE, ctypes.POINTER(w.DWORD)]
    kernel32.GetProcessHandleCount.restype = w.BOOL
    psapi.GetProcessMemoryInfo.argtypes = [
        w.HANDLE, ctypes.POINTER(PROCESS_MEMORY_COUNTERS_EX), w.DWORD]
    psapi.GetProcessMemoryInfo.restype = w.BOOL

    handle = kernel32.OpenProcess(0x1000, False, int(pid))  # QUERY_LIMITED, no VM_READ
    if not handle:
        return {"pid": int(pid), "available": False,
                "error": str(ctypes.WinError(ctypes.get_last_error()))}
    try:
        counters = PROCESS_MEMORY_COUNTERS_EX()
        counters.cb = ctypes.sizeof(counters)
        if not psapi.GetProcessMemoryInfo(handle, ctypes.byref(counters), counters.cb):
            return {"pid": int(pid), "available": False,
                    "error": str(ctypes.WinError(ctypes.get_last_error()))}
        handles = w.DWORD(0)
        if not kernel32.GetProcessHandleCount(handle, ctypes.byref(handles)):
            handles = None
        return {
            "pid": int(pid),
            "available": True,
            "private_bytes": int(counters.PrivateUsage),
            "working_set_bytes": int(counters.WorkingSetSize),
            "pagefile_bytes": int(counters.PagefileUsage),
            "peak_working_set_bytes": int(counters.PeakWorkingSetSize),
            "peak_pagefile_bytes": int(counters.PeakPagefileUsage),
            "page_fault_count": int(counters.PageFaultCount),
            "handle_count": int(handles.value) if handles is not None else None,
        }
    finally:
        kernel32.CloseHandle(handle)


def game_process():
    out = {}
    try:
        from game_process import find_game_process
        identity = find_game_process()
        out["identity"] = identity
        if identity:
            out["memory"] = process_memory(identity.get("pid"))
    except Exception as exc:
        out["error"] = f"{type(exc).__name__}: {exc}"
    return out


def petitplanet_process_count():
    try:
        raw = subprocess.run(
            ["tasklist", "/FI", "IMAGENAME eq PetitPlanet.exe", "/FO", "CSV", "/NH"],
            capture_output=True, text=True, errors="replace", timeout=8,
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0)).stdout
        return sum(1 for line in (raw or "").splitlines()
                   if '"PetitPlanet.exe"' in line or line.strip().lower().startswith("petitplanet.exe"))
    except Exception:
        return None


def memory_snapshot(include_game=True, include_processes=False):
    """System + this process + optional game process counters.

    All values are counters; no game address space is read here.
    """
    out = {**_now(), "app": {
        "version": APP_VERSION, "pid": os.getpid(),
        "python": sys.version.split()[0], "platform": platform.platform(),
    }}
    system = {}
    if is_windows():
        system.update(_global_memory_status())
        perf = _performance_info()
        if perf:
            system["performance"] = perf
        try:
            drive = os.environ.get("SystemDrive", "C:") + os.sep
            usage = shutil.disk_usage(drive)
            system["system_disk"] = {"path": drive, "total": usage.total,
                                     "used": usage.used, "free": usage.free}
        except Exception as exc:
            system["system_disk_error"] = f"{type(exc).__name__}: {exc}"
    out["system"] = system
    out["process"] = process_memory(os.getpid())
    if include_game:
        out["game"] = game_process()
    if include_processes:
        out["petitplanet_processes"] = petitplanet_process_count()
    return out


def append_jsonl(path, entry, max_bytes=2 * 1024 * 1024):
    """Append one JSON record, keeping the file bounded."""
    try:
        os.makedirs(os.path.dirname(path), exist_ok=True)
        if os.path.exists(path) and os.path.getsize(path) > max_bytes:
            keep = max(64 * 1024, max_bytes // 4)
            with open(path, "rb") as f:
                f.seek(-keep, os.SEEK_END)
                tail = f.read().split(b"\n", 1)[-1]
            with open(path + ".tmp", "wb") as f:
                f.write(tail)
            os.replace(path + ".tmp", path)
        with open(path, "a", encoding="utf8") as f:
            f.write(json.dumps(entry, ensure_ascii=False, default=str) + "\n")
    except OSError:
        pass
