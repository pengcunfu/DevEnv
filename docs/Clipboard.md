# 熔岩剪贴板

剪贴板历史模块，位于 `DevEnv.Core/Clipboard/`，界面是主窗口 SPA 的 `#/clipboard` 路由（Vue 页面，不再有独立 WPF 窗口）；按 `Ctrl+Space` 全局热键、托盘菜单或顶部菜单打开时都会显示主窗口并切到该路由。

## 源码位置

```
DevEnv.Core/Clipboard/
├── Models/
└── Services/          # HistoryStore / HistoryService / ConfigService 等
```

## 数据目录

用户数据在 `文档\FNSoftware\DevEnv\`（与主程序共用产品数据根；模块内路径见 `DevEnv.Core.Clipboard.Services.AppPaths`）。

用户使用说明见在线文档：[熔岩剪贴板](https://devenv.cn/guide/clipboard/getting-started)。
