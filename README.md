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
- **待办**：支持完成状态、到期时间与 Windows 原生提醒。
- **AI 对话**：兼容 OpenAI 接口，支持流式对话、图片粘贴和脚本生成。
- **脚本**：使用 C# 编写脚本，支持手动或定时执行、语法高亮和运行日志。
- **定时**：快捷创建关机、重启或锁屏任务，支持延时选择、重复执行与历史记录管理。
- **切换**：一键切换显示模式与系统主题，支持按日出日落自动切换主题与壁纸。
- **设置**：配置开机自启、全局快捷键、默认页面与托盘图标，可离线查看开源许可。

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
