# 智能助手-卡尔顿arknights

在Mac和Windows桌面上看Codex的任务进度。卡尔顿空闲时会睡觉，工作时会转圈，同时运行的任务越多，转得越快。任务结束后，点击头顶的星星就能回到对应会话。

这是受《明日方舟》卡尔顿启发的非官方桌面伙伴。两个版本共用同一套角色动画，分别使用Swift与AppKit、C#与WPF绘制透明窗口，通过本机数据与Codex桌面端联动。无需修改Codex安装文件。

## 下载即用

| 系统 | 下载应用 | 启动方式 |
| --- | --- | --- |
| macOS 13及以上，Apple芯片和Intel芯片通用 | [Kalton-macOS-Universal.zip](https://github.com/coffeefly87-wq/smart-assistant-kalton-arknights/releases/latest/download/Kalton-macOS-Universal.zip) | 解压后将`Kalton.app`移到“应用程序”，双击打开 |
| Windows 10/11 x64，需.NET Framework 4.8 | [Kalton-Windows-x64.zip](https://github.com/coffeefly87-wq/smart-assistant-kalton-arknights/releases/latest/download/Kalton-Windows-x64.zip) | 右键选择“全部解压”，打开`Kalton`文件夹，双击`Kalton.exe` |

[查看版本说明和SHA-256校验值](https://github.com/coffeefly87-wq/smart-assistant-kalton-arknights/releases/latest)。两个压缩包都内置动画，无需Python、原始GIF或开发工具。GitHub列出的“Source code”是开发用源码。Windows版请保留同一文件夹中的三个程序，两个辅助程序无需手动启动。

**Mac首次打开**　应用使用本地签名，未经Apple开发者ID签名或公证。如果系统提示无法验证开发者，请核对下载来源和校验值。确认信任后，按[Apple官方说明](https://support.apple.com/zh-cn/guide/mac-help/mh40616/mac)前往“系统设置 → 隐私与安全性”，为卡尔顿选择“仍要打开”。Windows版未使用代码签名证书。

卡尔顿默认出现在桌面右下角。右键角色可预览动作或开启专注模式。Mac用户还可以点击菜单栏的星光图标找回窗口或退出。打开Codex桌面端即可联动，等待授权提醒需要单独[配置钩子](#可选联动)。更新或卸载前，先关闭“随Codex启动和退出”并退出旧版，换好文件后再按需开启。

## 从源码运行

### macOS

使用带macOS 14或更新SDK的Xcode和Python 3.9及以上版本。在仓库根目录打开终端。

```bash
bash mac/prepare.sh
bash mac/test.sh
bash mac/build.sh
bash mac/smoke.sh
```

首次准备会下载固定版本的Windows便携包，核对SHA-256后只读取其中的动画数据，无需启动Windows程序。离线构建可设置`KALTON_ZIP`指向v1.0.0的本地压缩包，或设置`KALTON_CACHE`指向自己生成的`motion.dat`和`stars.dat`所在目录。切换素材时重新执行准备步骤。

构建结果为`outputs/Kalton-macOS-Universal.zip`和校验文件。[macOS构建流程](.github/workflows/macos.yml)在两种芯片上解压同一个应用，检查签名、启动、图像绘制与交互。开发者可在GitHub Actions中手动运行。

### Windows

准备64位Windows、.NET Framework 4.8、Windows PowerShell和64位Python 3.13。编译脚本使用Windows自带的Framework64编译器和WPF程序集。请在仓库根目录打开PowerShell。

```powershell
python -m venv .venv
$env:Path = "$PWD\.venv\Scripts;$env:Path"
python -m pip install -r work/requirements.txt
```

**先选择一套输入素材。**

- **卡尔顿版**　把有权使用的两份参考GIF按[素材说明](assets/README.md)放到`assets/spin.gif`和`assets/nod.gif`。
- **测试版**　没有这两份GIF时，运行`python work/restore/example.py`生成一套几何机器人测试图。脚本遇到同名文件会停止。换回卡尔顿时，请用自己的GIF替换这两份测试图并重新生成动画。

两种输入使用相同的动画编译器和桌面程序。首次构建会生成27段动作、共6124帧，并运行资源校验和交互测试。请预留约1 GB可用空间。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\work\rebuild.ps1 -RegenerateMotion -Test
Start-Process .\work\live\Kalton.exe
```

只改了C#代码时，去掉`-RegenerateMotion`即可复用动画缓存。分发或移动构建结果时，将`Kalton.exe`、`KaltonLink.exe`和`KaltonNotice.exe`放在同一目录。主程序一次只运行一个实例。

编译完成后，运行`python work/portable.py`可在`outputs`目录生成当前素材对应的便携包和SHA-256校验文件。

## 怎么互动

| 场景 | 动作与操作 |
| --- | --- |
| 空闲 | 入睡、打呵欠、进入熟睡。鼠标移到脸旁会跟随视线，停在中央会歪头。 |
| 轻抚 | 空闲且未开启专注模式时，松开鼠标按键，在两耳之间往返轻扫。 |
| 单击、双击和拖动 | 单击随机触发跳跃、爱心或双人旋转。双击摇摆，拖动时点头。 |
| 工作 | 任务越多转得越快。右键可切到专注模式，工作时改为安静读字。 |
| 任务完成 | 连续完成任务会触发眨眼或连跳。点击庆祝星星或常驻未读星星可跳到相应会话。 |
| 需要处理 | 等待授权和任务失败时显示提示。额度降至20%和10%时分级预警。只收到周额度时只显示周进度条。 |

右键菜单也可以预览动作、调整大小、切换置顶、隐藏额度或切换帧率。高帧率模式默认开启，实际帧率受显示器、桌面合成和系统负载影响。

## 可选联动

### Mac

- 将`Kalton.app`放到“应用程序”，在卡尔顿菜单中选择“随Codex启动和退出”。如果系统要求批准，请在“系统设置 → 通用 → 登录项”中允许对应后台项目。打开Codex桌面端后，卡尔顿会自动出现。按⌘Q退出Codex后，卡尔顿也会退出。只关闭窗口时，只要Codex仍在运行，卡尔顿就会留在桌面。手动退出卡尔顿后，下次启动Codex才会重新出现。
- 等待授权提醒适用于支持`PermissionRequest`的Codex。使用默认安装路径时，完整的`~/.codex/hooks.json`示例如下。如果已有配置，只需向`hooks.PermissionRequest`数组追加对应的钩子组，保留现有内容。若你设置了`CODEX_HOME`，请使用该目录下的配置文件。

```json
{
  "hooks": {
    "PermissionRequest": [
      {
        "hooks": [
          {
            "type": "command",
            "command": "/Applications/Kalton.app/Contents/MacOS/Kalton --notice",
            "timeout": 3
          }
        ]
      }
    ]
  }
}
```

在Codex CLI的`/hooks`里核对命令和路径后自行决定是否信任。钩子只显示等待状态，授权仍由使用者决定。卸载时移除对应钩子。详见[Codex钩子说明](https://developers.openai.com/codex/hooks/)。

### Windows

**随Codex启停**　先将三个程序放在固定目录，再右键开启“随Codex启动和退出”。程序会创建当前用户的启动快捷方式`KaltonLink.lnk`。监视器保留最小化的窗口，关闭最后一个Codex窗口时退出桌宠。手动退出后，本次窗口会话内不会立即重启。卸载前先关闭该选项。

**等待授权提醒**　如需使用`PermissionRequest`钩子，将三个程序复制到`%LOCALAPPDATA%\Programs\Kalton`。确认本机Codex支持此钩子后再配置。已有`hooks.json`时，请保留其他条目，在`hooks.PermissionRequest`数组中加入下面的对象，将路径改为本机的绝对路径。

```json
{
  "hooks": [
    {
      "type": "command",
      "command": "C:/YourPath/Kalton/KaltonNotice.exe",
      "timeout": 3
    }
  ]
}
```

如果尚无`hooks.json`，且安装路径无需额外的命令行引号，可以运行`python work/alerts/register.py`创建配置。脚本遇到已有配置会停止。请在Codex CLI的`/hooks`里核对路径并自行决定是否信任。提醒程序只报告等待状态，授权决定由使用者作出。卸载时移除对应钩子条目。

## 本地数据与兼容性

程序以只读方式打开`CODEX_HOME`下的状态数据库（Windows版读取`state_5.sqlite`，Mac版选择版本号最高的`state_*.sqlite`），增量读取`sessions`内的会话事件，识别运行状态、未读标记、标题和额度。未设置`CODEX_HOME`时默认使用用户目录下的`.codex`。界面可能显示会话标题，录屏前请检查。

Mac版偏好保存在当前用户的系统偏好设置，授权提醒文件位于`~/Library/Application Support/Kalton/Notices`。Windows版的专注偏好存放在`%LOCALAPPDATA%\Kalton\focus.txt`。授权提醒通过`Notices`目录传递会话标识、轮次标识、时间和工具类别。程序不上传会话数据。点击星星会调用本机的`codex://threads/`协议。

联动依赖Codex桌面端的本地数据结构、应用包标识和窗口特征。升级后如果出现“暂时无法读取任务状态”，可先用右键菜单预览动作，再检查本地数据结构是否变化。测试脚本使用模拟会话和独立的测试窗口。

## 开发与测试

| 路径 | 用途 |
| --- | --- |
| [mac](mac) | AppKit窗口、动画播放、任务读取、随Codex启停、测试和通用应用打包 |
| [work/live](work/live) | WPF窗口、任务读取、星星跳转、额度提醒、启停监视器 |
| [work/restore](work/restore) | 关键点、旋转插帧、布料解算、耳朵和表情、动画编译与测试 |
| [work/alerts](work/alerts) | 可选钩子注册及独立测试 |
| [work/rebuild.ps1](work/rebuild.ps1) | 编译、动画校验、交互和启停测试 |

```powershell
# 使用已生成的动画缓存运行回归测试
powershell -NoProfile -ExecutionPolicy Bypass -File .\work\rebuild.ps1 -Test
# 采样最终投影中的局部形变
python work/restore/projection.py
# 离屏测量绘制、复制耗时和垃圾回收次数
powershell -NoProfile -ExecutionPolicy Bypass -File .\work\restore\budget.ps1
```

## 许可

本仓库的程序代码、构建工具和几何测试图生成脚本采用[MIT许可证](LICENSE)。源码中未附原始GIF和角色动画缓存。Releases中的卡尔顿便携版内置运行所需的动画，角色、游戏名称及第三方美术素材的权利归各自权利人所有，不在代码许可范围内。本项目与鹰角网络、OpenAI均无官方关联。
