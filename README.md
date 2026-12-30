# 智能助手-卡尔顿arknights

在Windows桌面上看Codex的任务进度。卡尔顿空闲时会睡觉，有任务就开始转圈，同时运行的任务越多，转得越快。任务结束时，点击头顶的星星就能回到对应会话。

这是受《明日方舟》卡尔顿启发的非官方桌面伙伴，使用C#和WPF实现。它作为独立透明窗口运行，读取本机Codex桌面端的状态。无需修改Codex安装文件。

## 下载即用

**[下载Windows x64便携版](https://github.com/coffeefly87-wq/smart-assistant-kalton-arknights/releases/latest/download/Kalton-Windows-x64.zip)** · [查看版本说明和SHA-256校验值](https://github.com/coffeefly87-wq/smart-assistant-kalton-arknights/releases/latest)

1. 下载`Kalton-Windows-x64.zip`，右键选择“全部解压”。GitHub列出的两个“Source code”文件是开发用源码。
2. 打开解压后的`Kalton`文件夹，双击带卡尔顿图标的**`Kalton.exe`**。卡尔顿会出现在桌面右下角。
3. 打开Codex桌面端即可联动。右键卡尔顿可以预览动作、打开专注模式或选择“随Codex启动和退出”。

便携版内置角色动画，无需Python、原始GIF或管理员权限。适用于安装了.NET Framework 4.8的64位Windows 10/11。请将三个程序保留在同一目录，两个辅助程序无需手动启动。等待授权提醒需另行[配置钩子](#可选联动)。

程序未使用代码签名证书。请从本仓库的Releases下载，核对校验值。更新前先从右键菜单退出旧版，如果已开启自动联动，先关闭该选项，换好文件后再按需开启。

## 从源码运行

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

程序以只读方式打开`CODEX_HOME`下的`state_5.sqlite`，增量读取`sessions`内的会话事件，识别运行状态、未读标记、标题和额度。未设置`CODEX_HOME`时默认使用用户目录下的`.codex`。界面可能显示会话标题，录屏前请检查。

专注偏好存放在`%LOCALAPPDATA%\Kalton\focus.txt`。授权提醒通过`Notices`目录传递会话标识、轮次标识、时间和工具类别。程序不上传会话数据。点击星星会调用本机的`codex://threads/`协议。

联动依赖Codex桌面端的本地数据结构、应用包标识和窗口特征。升级后如果出现“暂时无法读取任务状态”，可先用右键菜单预览动作，再检查本地数据结构是否变化。测试脚本使用模拟会话和独立的测试窗口。

## 开发与测试

| 路径 | 用途 |
| --- | --- |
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
