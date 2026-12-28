"""Local map entry point, also used for frozen worker subprocesses."""
import ctypes
import json
import os
from pathlib import Path
import sys
from urllib.request import urlopen

ROOT = Path(__file__).resolve().parent
URL = "http://127.0.0.1:8791/"


def watch_desktop(pid, server):
    """Bind the service to the original desktop process, not just its PID."""
    import threading
    from ctypes import wintypes
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
    kernel.OpenProcess.restype = wintypes.HANDLE
    kernel.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
    kernel.WaitForSingleObject.restype = wintypes.DWORD
    kernel.CloseHandle.argtypes = [wintypes.HANDLE]
    handle = kernel.OpenProcess(0x00100000, False, pid)  # SYNCHRONIZE only
    if not handle:
        return False

    def wait_for_exit():
        try:
            kernel.WaitForSingleObject(handle, 0xFFFFFFFF)
        finally:
            kernel.CloseHandle(handle)
        if server.stop_service():
            os._exit(0)

    threading.Thread(target=wait_for_exit, daemon=True).start()
    return True


def main():
    if not getattr(sys, "frozen", False):
        sys.path.insert(0, str(ROOT / "Lib/site-packages"))
    if "--check" not in sys.argv[1:] or sys.argv[1:2] == ["--worker"]:
        if not ctypes.windll.shell32.IsUserAnAdmin():
            raise PermissionError("地图服务需要管理员权限。请从桌面启动器启动，并确认 Windows 权限提示。")
    if sys.argv[1:2] == ["--worker"]:
        import capture_worker
        del sys.argv[1]
        return capture_worker.main()

    import snapshot_server as server
    if "--check" in sys.argv:
        import snapshot_collect, numpy, PIL.Image
        for path in ("snapshot_view.html", "renderer/snapshot_view.js", "icons/manifest.json",
                     "map-assets/view.css", "map-assets/road-palette.js",
                     "map-assets/models-3d.json", "map-assets/site-map.json",
                     "map-assets/vendor/three.min.js", "state/terrain_names.json"):
            if not (ROOT / path).is_file():
                raise FileNotFoundError(path)
        return 0

    # SO_REUSEADDR allows duplicate listeners on Windows, unlike Unix.
    server.QuietHTTPServer.allow_reuse_address = False
    desktop = next((int(arg.split("=", 1)[1]) for arg in sys.argv[1:]
                    if arg.startswith("--desktop-pid=")), None)
    open_page = desktop is None and "--no-browser" not in sys.argv
    try:
        httpd = server.QuietHTTPServer(("127.0.0.1", 8791), server.Handler)
    except OSError as exc:
        if exc.winerror != 10048:
            raise
        with urlopen(URL + "api/health", timeout=2) as response:
            status = json.load(response)
        if not status.get("ok") or "capture_requests" not in status:
            raise RuntimeError("端口 8791 被其他程序占用。") from exc
        if not status.get("elevated"):
            raise RuntimeError("旧版或非管理员服务占用 8791，请先停止旧服务。")
        if open_page:
            os.startfile(URL)
        return 0

    with httpd:
        if desktop is not None and not watch_desktop(desktop, server):
            return 1  # Launcher already closed during service startup.
        server._cleanup_stale_state_files()
        if open_page:
            os.startfile(URL)
        httpd.serve_forever()


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception as error:
        if not getattr(sys, "frozen", False) or len(sys.argv) > 1:
            raise
        ctypes.windll.user32.MessageBoxW(None, str(error), "资源地图启动失败", 16)
        sys.exit(1)
