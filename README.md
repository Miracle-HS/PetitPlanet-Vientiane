# 星布谷地 · 万象（PetitPlanet Vientiane）

《星布谷地》的非官方 Windows 桌面工具。想查物品、菜肴或友邻资料，可以直接打开 **万象收藏**；想看当前岛屿有哪些资源、分布在哪里，可以在浏览器中打开 **资源地图**。

**[下载 Windows x64 便携包](https://github.com/Miracle-HS/PetitPlanet-Vientiane/releases/latest/download/PetitPlanetMap.zip)** · [查看版本记录与校验值](https://github.com/Miracle-HS/PetitPlanet-Vientiane/releases) · [反馈问题](https://github.com/Miracle-HS/PetitPlanet-Vientiane/issues)

> [!WARNING]
> 地图抓取会读取游戏进程快照，可能违反游戏用户协议并带来账号风险。请先了解游戏规则，再决定是否使用。只查收藏资料时，无需启动地图服务或抓取游戏数据。

## 第一次使用

1. 在 Windows 10 / 11（64 位）上下载 Release 附件 `PetitPlanetMap.zip`，不要下载 GitHub 自动生成的 `Source code` 压缩包。
2. 将整个压缩包解压到可写目录。保留 `MapService.exe`、`_internal/` 和 `icons-hd/` 的相对位置，不要只复制启动器。
3. 打开解压目录中的 `PetitPlanetMap.exe`。启动器需要管理员权限，请先核对文件来源，再确认 Windows 权限提示。便携包自带 Python 运行时，无需另装 Python。

### 查资料：万象收藏

点击 **万象收藏** 即可离线浏览。按 **Ctrl + F** 搜索全部收藏，也可以按类别查找：

| 想查什么 | 从哪里看 |
| --- | --- |
| 植物、家具、杂物、服饰 | 进入对应分类，点开条目查看图片和资料 |
| 鱼类、昆虫、海滨生物或菜谱 | 进入「生物」或「菜肴」查看图鉴 |
| 友邻的生日和送礼偏好 | 进入「友邻」查看档案 |

### 看岛屿：资源地图

1. 在游戏中抵达岛屿，回到启动器点击 **启动服务**。
2. 点击 **打开资源地图**，默认浏览器会打开 [本机地图](http://127.0.0.1:8791/)。
3. 点击 **单次抓取** 生成当前岛屿快照。需要定时更新时，选择 5、10、30 或 60 秒的间隔，再点击 **持续抓取**。
4. 在 **地图图例** 中勾选资源类型，点击地图标记查看详情。看分布时用平面视图，查看地形时可切回立体视图。

地图显示的是最近一次抓取的快照。**停止持续抓取** 只暂停刷新；**停止服务** 或关闭启动器主窗口会清除本次地图快照，保留图鉴进度。

## 常见问题

- **地图显示「还没有岛屿快照」？** 打开页面不会自动抓取。确认已进入岛屿，再点「单次抓取」。
- **提示端口 8791 被占用？** 先在旧版启动器中停止服务，确认没有其他程序占用此端口，再重新启动服务。
- **找不到 `MapService.exe` 或图标缺失？** 确认下载的是便携包，并完整解压到新目录，不要在压缩软件里直接双击运行。
- **如何反馈问题？** 请附上工具版本、游戏版本、操作步骤和完整报错。分享截图前可开启地图的「隐私模式」，并检查是否仍有玩家信息。

## 源码与资源

桌面启动器和收藏界面位于 [desktop/](desktop/)，本地服务入口为 [launcher.py](launcher.py)，地图页面和渲染逻辑分别位于 [snapshot_view.html](snapshot_view.html) 与 [renderer/](renderer/)。

[打包脚本](build_portable.py) 使用 64 位 CPython 3.14、PyInstaller 和 Windows .NET Framework 工具链。`collection/`、`neighbors/`、`icons/` 和 `icons-hd/` 等资源未纳入 Git，单独克隆仓库不能直接构建完整便携包。只想使用工具，请下载 Release 附件。

## 许可与声明

本项目与游戏官方无关联。游戏名称、商标、图像及相关资料归各自权利人所有。图片和资料来源见便携包内的 `ASSET-SOURCES.md`。

仓库根目录的 [LICENSE](LICENSE) 为 GPL-3.0，不覆盖上游或第三方内容。资源地图基于 [PetitPlanet Resource Map v1.1.2](https://github.com/WeskNissenFOX/petitplanet-resource-map/tree/v1.1.2)，其原创代码和自制素材适用 [PolyForm Noncommercial 1.0.0](LICENSE-Resource-Map.txt)。游戏素材与衍生模型另见[上游第三方声明](THIRD_PARTY_NOTICES.md)及[万象素材来源](ASSET-SOURCES.md)。本工具仅供非商业使用，再分发前请核实各部分的授权。
