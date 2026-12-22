<div align="center">

# 星团 · OrbitDesk

**两颗小星球，分别看着你的 Codex 和 Antigravity。**

任务跑到哪了，哪边在等你确认，额度还剩多少，抬眼就能看到。

[**下载 Windows x64 单文件版**](https://github.com/broken-1/OrbitDesk/releases/latest/download/OrbitDesk.exe)　·　[版本记录](https://github.com/broken-1/OrbitDesk/releases)　·　[反馈问题](https://github.com/broken-1/OrbitDesk/issues)

<img src="docs/images/dual.png" width="270" alt="双星模式，左侧 Codex 正在工作，右侧 Antigravity 等待确认"><img src="docs/images/clock.png" width="270" alt="星轨时钟，小行星沿刻度走秒"><img src="docs/images/hour.png" width="270" alt="整点的笑脸与流星">

双 Agent 监控　·　双皮肤切换　·　星轨时钟　·　整点流星

</div>

## 开始使用

1. 下载 [OrbitDesk.exe](https://github.com/broken-1/OrbitDesk/releases/latest/download/OrbitDesk.exe)，放到一个固定文件夹，双击运行。
2. 打开并登录 Codex 或 Antigravity。星团自动识别桌面窗口，双开时左边是 Codex，右边是 Antigravity。
3. 拖动小方块选择位置。右键可切换皮肤、调整大小、切换置顶、贴边隐藏、开机自启或查看版本号与检查更新。

适用于 64 位 Windows，依赖系统的 .NET Framework 4.8 和 Windows SQLite。只需要一个 EXE。关闭窗口后，只要 Windows 商店版 Codex 或 Antigravity 桌面进程仍在后台运行，星团就会继续监控。最小化的窗口也参与监控。没有检测到客户端时，星团会自动变成不置顶的时钟。

## 四个页面，左右切换

从左到右依次是 **时钟、动态、剩余额度、并行任务**。双开时，动态页变成双星。两款软件的额度和任务分别汇总在后两页。

<div align="center">
<img src="docs/images/both-quota.png" width="285" alt="同页查看 Codex 和 Antigravity 的剩余额度与重置时间">
<img src="docs/images/both-tasks.png" width="285" alt="两款软件的任务按状态排列，等待确认的任务在前">
</div>

白色星球戴着交叉星环时，任务正在运行。橙色星球歪头等你确认，点击它就能回到对应软件。绿色星球会在任务完成时轻跳两下，红色星球表示出错。

| 想做什么 | 操作 |
| --- | --- |
| 回到正在工作的软件 | 点击对应星球 |
| 打开对应会话 | 点击首页「等待你」或并行任务页的会话卡片。Codex 按会话 ID 打开。Antigravity 通过 Windows 无障碍接口按 ID 选择侧边栏里的会话，请展开侧边栏和相应分组。 |
| 查看任务 | 双星模式点击任务名，或点击最右侧导航点 |
| 查看额度与重置时间 | 点击对应百分比或第三个导航点，按 F5 原地刷新；额度页点击 Antigravity 卡片可切换模型组 |
| 查看时钟 | 点击最左侧导航点。时钟自动取消置顶，返回后恢复原设置 |
| 查看完整任务名 | 悬停在任务名上，详情卡会自动换行，双星模式只暂停当前侧的滚动 |
| 翻页或调整大小 | 滚轮翻页，Ctrl + 滚轮缩放 |
| 切换皮肤 | 右键 → **皮肤** → 在「星团经典」与「极简大字」间即时切换 |
| 查看版本与更新 | 右键 → **版本 v1.2.0**，可复制版本与路径、手动检查更新或打开发布页 |
| 收起到屏幕边缘 | 拖至任意边缘，鼠标移开约一秒。移回小星球即可展开 |
| 回到主界面 | 按 Esc，或者等待 10 秒 |

## 双皮肤风格

右键菜单可随时切换 **「星团经典」**（奶白复古小电视 + 动画小星球）与 **「极简大字」**（哑光钛灰外框 + 高对比大字状态卡片）。

<div align="center">
<img src="docs/images/poster-dual.png" width="250" alt="极简大字双开模式">　<img src="docs/images/poster-tasks.png" width="250" alt="极简大字并行任务页">　<img src="docs/images/poster-clock.png" width="250" alt="极简大字时钟">
</div>

<div align="center">
<img src="docs/images/poster-6states.png" width="760" alt="极简大字六种状态总览">
</div>

<div align="center">
<img src="docs/images/rest.png" width="250" alt="多任务卫星与灰色休息状态">　<img src="docs/images/night-work.png" width="250" alt="星团完整窗口，模拟 23:00 的 Codex 工作状态">
</div>

并行任务会带来环绕的小卫星。额度耗尽、任务停下后，星球会变灰休息。当地时间 23:00 至次日 06:00，所有状态下的小星球都会戴上睡帽，包括时钟和并行任务页。时钟模式下，星空缓慢闪烁，每到整点会有一阵流星雨。

页面图片使用示例任务与模拟时间展示不同状态，额度和任务名称以本机数据为准。

## 数据来源与兼容性

- **Codex** 通过本机 Codex App Server 查询额度，以只读方式访问本地会话索引和近期会话事件。额度周期取决于账号实际返回的数据。
- **Antigravity** 读取本地会话摘要，并检查进行中及结束会话的步骤状态（识别等待、报错与中断），通过运行中的语言服务在本机回环地址查询模型额度并按周期升序展示。适配 Windows 桌面版 2.40+。内部接口或数据库结构变动可能影响识别。
- **等待你** 表示检测到 Codex 的权限请求、提问或 Antigravity 的等待步骤（极简大字皮肤还会区分「等你批准」与「等你回答」）。收到结果后会重新判断状态。自动批准的命令也可能短暂显示等待，客户端没有写入状态时可能漏报。
- **刷新** 正常情况下约每 1.5 秒检查窗口和任务，每 2 分钟在后台刷新额度。刷新期间保留上次读数。刷新失败或额度周期已过时，额度页会标注上次读数及时间。按 F5 或右键「刷新额度」会在当前页原地刷新并显示「刷新中」。等待授权等状态由本地记录推断，可能有延迟。
- **隐私** 星团在本机处理任务名与会话事件，额度查询交给对应客户端；不会在后台静默联网，仅在你手动点击「检查更新」时访问 GitHub Releases API。屏幕共享时，任务名称可能对他人可见。
- **设置** 窗口位置、大小等保存在 `%LOCALAPPDATA%\OrbitDesk\settings.json`。开机自启使用当前用户的 Windows 启动项。移动或删除 EXE 前，先在右键菜单取消开机自启。

## 从源码构建

在 Windows 上安装 .NET Framework 4.8 后，从仓库根目录用 PowerShell 执行以下命令。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\src\Build.ps1
```

生成文件为 `src\OrbitDesk.exe`。程序使用 C# 和 WPF，图标与版本号元数据随编译嵌入。版本号定义在 `Version.cs`，窗口交互在 `App.cs`，绘制和动画在 `Display.cs`，任务与额度读取在 `Monitor.cs`。

## 反馈

请在 [Issues](https://github.com/broken-1/OrbitDesk/issues) 中附上 Windows 版本、客户端版本、复现步骤及脱敏截图。请勿提交登录文件、令牌或完整会话记录。

星团是独立开发的桌面工具。Codex、Antigravity 的名称和标识归各自权利人所有，用于标识对应客户端。
