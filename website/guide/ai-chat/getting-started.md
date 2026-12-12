# AI 助手 · 快速开始

「AI 助手」是燧岚开发盒子的独立 AI 对话窗口，内置独立的 WebView2，把常用的国内外 AI 对话站点收进同一个窗口，支持通过 `Ctrl+Alt+I` 全局热键直接唤起，并在站点之间快速切换。

::: tip
AI 站点加载在独立窗口中，与主窗口的 Vue 界面互不干扰；关闭窗口时会释放浏览器控件，但登录态与各站点的上次访问地址会保留，下次打开继续使用。
:::

## 系统要求

| 项目 | 要求 |
|------|------|
| 操作系统 | Windows 10 / 11（与燧岚开发盒子相同） |
| 运行时 | 随燧岚开发盒子安装（.NET 10 Desktop Runtime） |
| WebView | [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) |

## 内置站点

- **国内**：豆包、通义千问、DeepSeek、智谱清言、Kimi、文心一言、腾讯元宝、讯飞星火、秘塔 AI 搜索
- **国际**：ChatGPT、Claude、Gemini、Grok、Microsoft Copilot、Perplexity、Mistral Le Chat、Poe、Qwen Chat

站点目录内置在程序中，站点改版或换域名后随版本更新；登录域名不会写进「上次访问地址」。

## 打开方式

1. 启动燧岚开发盒子。
2. 按 `Ctrl+Alt+I` 唤出 AI 助手窗口（可在「设置 → 快捷键」修改）；也可以从主窗口顶部「实用工具 → 窗口入口 → AI 助手」打开。
3. 顶部按「国内 / 国际」分组显示站点图标，点图标即切换到对应站点；图标用字母缩写表示，右下角的小圆点是站点品牌色，悬停可看完整名称。
4. 顶部还提供「新对话」「后退 / 前进 / 刷新」「在浏览器打开」；右侧显示加载状态。

## 站点切换与记忆

- 切换站点会用同一个 WebView 导航到目标站点，只保留一个聊天页，内存占用最低；切换期间未发送的草稿或正在生成的回答会丢失。
- 每个站点会记住上次访问地址，下次切回该站点时优先恢复；点「新对话」回到站点首页。
- 后退 / 前进跨站时，顶部下拉框会跟随当前页面所属站点自动切换。
- 关闭窗口只隐藏并释放浏览器控件；再次打开会恢复上次站点与页面，登录态由 WebView2 用户目录保留。

## 登录与限制

- 豆包、通义千问、DeepSeek、智谱清言、Kimi 等国内站点通常支持扫码或手机号登录。
- ChatGPT、Claude、Gemini、Microsoft Copilot 等国际站点可能因 Google / OpenAI 的嵌入浏览器策略拒绝登录；此时可点「在浏览器打开」转到默认浏览器，或使用站点支持的其它登录方式。
- 窗口只放行 `http` / `https` / `about:blank` 导航；`file:`、可执行文件等会被拦截。
- 摄像头 / 麦克风权限默认只对当前站点的麦克风请求放行，其它权限一律拒绝。

## 配置目录

```text
文档\FNSoftware\DevEnv\AiChat\config.json
```

记录上次使用的站点与各站点的上次访问地址（只保留 origin + path，剥离查询参数），与主程序 `data.json` 分开。浏览器登录态与缓存在 `文档\FNSoftware\DevEnv\AppData\WebView2\`，与主窗口、熔岩翻译共用。

## 说明

- 全局热键默认 `Ctrl+Alt+I`，若被其它程序占用，启动时会用托盘气泡提示注册失败，可在「设置 → 快捷键」换一个组合键。
- 自检命令：`DevEnv.exe --aichat-check %TEMP%\aichat.txt`，只验证窗口、站点目录与 WebView2，不访问外网。
