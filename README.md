# WallpaperGlass · 壁纸透出

**让 Claude、Codex 和 Antigravity 的窗口背后，直接显示你正在用的 [Wallpaper Engine](https://www.wallpaperengine.io/) 动态壁纸。**

在 Wallpaper Engine 里换一张壁纸，三个 AI 编程软件的背景会跟着一起换。场景壁纸的粒子、水面和时钟，视频壁纸的画面，都是实时的，不是截图。

[English](#english) · [下载](https://github.com/AlbertAlchemist/WallpaperGlass/releases/latest)

![示意图：软件窗口半透明，后面垫着 Wallpaper Engine 的实时画面，桌面图标不会露出来](docs/how-it-works.svg)

## 和 Wallpaper Engine 的联动

- **自动跟随**：读取 Wallpaper Engine 当前选中的壁纸，你一换，窗口背后也很快跟着换。
- **真正的动态画面**：画面由 Wallpaper Engine 自己渲染，场景和视频壁纸都能动。
- **只有壁纸，没有桌面图标**：不是简单地把窗口调透明，桌面图标和后面的其他窗口都不会露出来。
- **窗口最大化也照样动**：即使 Wallpaper Engine 设成了「其他程序最大化时停止」，也不用改设置。
- **画面对齐桌面**：移动窗口时，看到的是壁纸对应的那一块，像一块玻璃。

不修改 Claude、Codex、Antigravity 的任何文件，不注入代码，不需要重启它们。退出后窗口立刻恢复原样。

## 怎么用

需要 64 位 Windows 11，并且 Wallpaper Engine 正在运行。

1. 到 [Releases](https://github.com/AlbertAlchemist/WallpaperGlass/releases/latest) 下载 zip，解压到一个固定的文件夹
2. 双击 `WallpaperGlass.exe`
3. 打开 Claude、Codex 或 Antigravity，背景就是你的壁纸了

右键点击托盘里的紫蓝色圆形图标，可以：

- 单独开关每个软件，拖动滑块调不透明度（50%～100%，默认 86%）
- 切换模式：

| 模式 | 效果 |
| --- | --- |
| 动态壁纸（默认） | 使用这些软件时播放动态，切走约 20 秒后换成静态图 |
| 静态壁纸 | 只显示壁纸的静态图，最省资源 |
| 直接透明 | 只把窗口调透明，会看到后面的窗口和图标 |

## 占用多少性能

动态画面只在你正在使用这些软件时播放，用电池时自动改成静态图。

| 状态 | Wallpaper Engine 显卡占用 | Wallpaper Engine 内存 | 本工具内存 |
| --- | --- | --- | --- |
| 正在使用 | 约 14%～22% | 约 200 MB，另占显存约 140 MB | 约 40 MB |
| 切走约 20 秒后 | 接近 0 | 约 30 MB | 约 40 MB |

在一台 RTX 3070 笔记本、1920×1080 屏幕上，用一张场景壁纸测得，不同壁纸差别会很大。

## 工作原理

1. 用 Windows 的分层窗口属性，把目标软件的窗口调成半透明。
2. 从 Wallpaper Engine 的 `config.json` 读取当前显示器选中的壁纸。
3. 用 Wallpaper Engine [官方命令行](https://help.wallpaperengine.io/en/functionality/cli.html)的 `-playInWindow`，在屏幕外开一个无边框的壁纸窗口。
4. 在目标软件正后方垫一个窗口，用 DWM 缩略图把那份实时画面贴上去，并按窗口位置裁剪。
5. 不使用时关闭第 3 步的窗口，改显示 Wallpaper Engine 保存的静态图。

## 已知限制

- 透明度作用于整个窗口，所以文字也会稍微变淡。觉得看不清就把不透明度调高。
- 浅色主题下的效果没有测试过。
- 只在单显示器上测试过。窗口跨两块屏幕时，只有主要所在的那块有壁纸。
- 如果 Wallpaper Engine 里开启了视频声音，动态播放时可能会出声。
- 菜单目前只有中文。

## 常见问题

**Windows 提示「Windows 已保护你的电脑」？**
这个 exe 没有数字签名。点「更多信息」→「仍要运行」，或者按下面的方法自己编译。

**强制结束进程后，窗口还是半透明？**
再打开一次工具，从托盘菜单退出；或者运行 `WallpaperGlass.exe --restore`。

**怎么开机自启？**
按 `Win + R` 输入 `shell:startup`，把 `WallpaperGlass.exe` 的快捷方式放进去。

**怎么卸载？**
从托盘退出，然后删除文件夹。设置和日志都在同一个文件夹里，没有别的残留。

## 自己编译

只用 Windows 自带的 C# 编译器，不需要安装任何东西：

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

生成的文件在 `dist\WallpaperGlass.exe`。

## English

**WallpaperGlass shows your live [Wallpaper Engine](https://www.wallpaperengine.io/) wallpaper behind the Claude, Codex and Antigravity desktop apps on Windows 11.**

Switch wallpapers in Wallpaper Engine and all three apps follow shortly after. Scene and video wallpapers stay animated, because Wallpaper Engine itself renders them.

- **Wallpaper only.** Desktop icons and other windows never show through.
- **Nothing is patched.** No app files are changed, no code is injected, and no restart is needed. Exit from the tray and every window goes back to normal.
- **Plays only while you use it.** About 20 seconds after you switch away, it drops to a still picture and frees the GPU. On battery it always uses the still.
- **Works when maximized,** even if Wallpaper Engine is set to stop for maximized apps.

Download the zip from [Releases](https://github.com/AlbertAlchemist/WallpaperGlass/releases/latest), unzip it and run `WallpaperGlass.exe` while Wallpaper Engine is running. Right-click the tray icon to turn apps on or off, set opacity, or change mode. The menu is in Chinese only for now.

Text fades slightly too, since opacity applies to the whole window. Light themes and multi-monitor setups are untested.

## 说明

作者：[AlbertAlchemist](https://github.com/AlbertAlchemist)，与 [Claude Code](https://claude.com/claude-code) 协作完成。以 [MIT](LICENSE) 许可证发布。

这是非官方工具，与 Wallpaper Engine、Anthropic、OpenAI 和 Google 均无关联。使用前需要自己拥有 Wallpaper Engine。
