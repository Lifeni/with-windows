<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/banner-dark.svg">
  <img src="assets/banner-light.svg" alt="With Windows">
</picture>

# With Windows

面向 Windows 11 的 WinUI 3 轻量托盘工具箱，支持 Windows 11 22H2 及以上版本，仅提供 x64 安装器与便携包。

<p>
  <img alt="版本" src="https://img.shields.io/github/v/release/Lifeni/with-windows?label=%E7%89%88%E6%9C%AC">
  <img alt="协议" src="https://img.shields.io/github/license/Lifeni/with-windows?label=%E5%8D%8F%E8%AE%AE">
</p>

> 本项目由 AI 协作完成：代码、文档与迭代均经 AI 生成和优化。

## 功能

- **记事**：自动保存、查找替换和状态栏。
- **待办**：完成状态、到期时间与 Windows 原生提醒；首次执行示例初始化时，若无待办数据则附带示例待办。
- **AI 对话**：兼容 OpenAI 接口，支持流式对话、图片粘贴和脚本生成。
- **脚本**：使用 C# 编写脚本，支持手动或定时执行、语法高亮和运行日志；首次执行示例初始化时，若无脚本数据则附带示例脚本。
- **定时**：在添加对话框中快捷选择关机、重启或锁屏动作，以及 5、10、15、30 分钟、1、2 小时或自定义分钟数延迟；任务行标题显示配置延迟与执行动作（如“30 分钟后执行关机”），副标题显示预计或已执行的具体时间与状态，状态文字使用系统语义色区分；任务注册到 Windows 任务计划程序，应用退出后仍会执行，也可在其他应用中修改，进入定时页、重新激活窗口或打开托盘菜单时会自动同步外部修改，托盘菜单展示最近添加的待执行定时任务；已完成、失败与已错过记录可手动删除，已完成任务还可按原延迟重复执行。
- **切换**：一键循环切换显示模式与 Windows 亮暗主题；显示模式候选至少选择两项，恰好两项时锁定已选项，再勾选一项后即可调整；主题可按当前位置的日出日落自动切换，并分别设置亮色与暗色壁纸；定位不可用时按默认的 `07:00` / `19:00` 切换。
- **设置**：开机自启、显示 / 隐藏窗口快捷键、默认打开页面与托盘图标样式；默认使用细线闪电图标，并随亮暗主题自动换色；「关于」内可离线查看开源与第三方组件许可。

## 截图

截图同时展示浅色与深色主题，各四张。

<table>
  <tr>
    <td width="50%"><img src="docs/images/notepad.png" width="100%" alt="记事页面（浅色）"></td>
    <td width="50%"><img src="docs/images/todo.png" width="100%" alt="待办页面（深色）"></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/ai-chat.png" width="100%" alt="AI 对话页面（深色）"></td>
    <td width="50%"><img src="docs/images/scheduled-tasks.png" width="100%" alt="脚本页面（深色）"></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/timers.png" width="100%" alt="定时页面（浅色）"></td>
    <td width="50%"><img src="docs/images/timer-editor.png" width="100%" alt="添加定时任务对话框（深色）"></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/switch.png" width="100%" alt="切换页面（浅色）"></td>
    <td width="50%"><img src="docs/images/settings.png" width="100%" alt="设置页面（浅色）"></td>
  </tr>
</table>

## 许可证

本项目使用 [MIT 许可证](LICENSE)，第三方组件声明见 [THIRD_PARTY_NOTICES.txt](src/WithWindows.App/Assets/THIRD_PARTY_NOTICES.txt)。应用内可在「设置 → 关于 → 开源与第三方组件」查看同一份声明和各项许可原文。
