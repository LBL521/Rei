<p align="center">
  <a href="docs/rei-poster.png">
    <picture>
      <source media="(max-width: 640px)" srcset="docs/rei-poster.png">
      <source media="(prefers-reduced-motion: reduce)" srcset="docs/rei-cover.webp">
      <img src="docs/rei-preview.webp" alt="Rei 桌面收纳演示。切换左侧分组，搜索「学业」，再点「找图标」定位到参考文献。">
    </picture>
  </a>
</p>

<p align="center">
  <strong><a href="https://github.com/LBL521/Rei/releases/download/v0.12.1/Rei-0.12.1-win-x64.zip">下载 Rei 0.12.1 · Windows 11 x64 便携版</a></strong>
  &nbsp; · &nbsp; <a href="https://github.com/LBL521/Rei/raw/refs/heads/main/docs/rei-demo.mp4">下载 14 秒演示视频</a>
  &nbsp; · &nbsp; <a href="docs/rei-poster.png">高清分享海报</a>
</p>

# Rei

把文件和快捷方式收进桌面两侧，给壁纸留出中间的空间。点击标签切换分组，忘了文件在哪一组时，搜文件名就能定位。分组和拖动图标都不会改变原文件的位置。

[版本说明](https://github.com/LBL521/Rei/releases/tag/v0.12.1) · [历史版本](https://github.com/LBL521/Rei/releases)

## 第一次使用

1. 下载 `Rei-0.12.1-win-x64.zip`，完整解压到固定文件夹。双击 **Rei.exe**，按 **Win + D** 回到桌面。
2. 首次启动使用 Windows 原生图标。如果想让已归组的图标只显示一次，点分组右上角的 **… → 桌面图标 → 收纳去重**。
3. 点 **… → 按名称和类型整理**，先看各组数量，确认后再应用。整理会保留你选择的图标模式，也可以跳过这一步手动分组。
4. 在收纳去重模式下，点 **… → 切换为双栏标签**。用滚轮换组，按住 **Shift** 滚动可以在当前组翻页。点放大镜可以搜索所有组和桌面独立图标。

> **从旧版升级**　先从托盘退出旧版，再打开新版。新旧版本沿用同一份本机配置。如果设置过登录启动且解压位置有变化，请把快捷方式的目标改为新版的 `Rei.exe`。

## 双栏与图标

![双栏标签，左侧切换资料分类，右侧切换工具分类](docs/tabs.png)

*演示视频和截图均使用示例文件和示意壁纸。*

| 想做什么 | 操作 |
|---|---|
| 挪动或缩放整栏 | 拖动标题左侧的六个小点，拖动四边或四角调整大小 |
| 调整标签顺序 | 拖到其他标签上可换序或跨栏移动，拖到桌面空白处可单独成框 |
| 改变图标归属 | 拖到目标标签即可归组。拖回桌面时，浅蓝色方框预览最近空位，按 Esc 可取消 |
| 保持桌面整齐 | 散放图标自动对齐网格，新建文件和解散分组时也会避开已有图标和面板 |
| 自动收起 | 打开 **… → 专注模式**，悬停时展开，移开后收起 |
| 调整背景 | 点 **… → 背景与透明度**。检测到 Wallpaper Engine 后，磨砂外观会使用半透明底色 |
| 找回原来的分组窗口 | 选择 **… → 切回独立分组** |

## 两种桌面模式

| | Windows 原生 | 收纳模式 |
|---|---|---|
| 桌面图标 | 保留系统图标，分组提供额外入口 | 已收纳的项目仅在组里显示 |
| 独立图标的拖动 | Windows 处理 | Rei 处理 |
| 如何开启 | 首次启动默认使用 | 在「… → 桌面图标」中选择「收纳去重」 |
| 解散分组 | 移除入口，原图标仍在 | 整组图标排回桌面空位 |

收纳模式临时接管系统图标列表的显示与输入。单击托盘里的 Rei 图标可暂时切回 Windows 原桌面，再点一次返回。退出或解散最后一组会恢复 Windows 图标。解散时请点击**分组标题的「…」**。文件右键菜单中的「删除」会删除实际文件或快捷方式。

## 常用操作

| 目标 | 操作 |
|---|---|
| 收起所有分组 | 点击「全部收起」。点击收起后的小条即可展开 |
| 只展开左右各一组 | 在独立分组布局中选择「一键布局 → 两侧各展开一组」 |
| 还原整理前的分类 | 选择「… → 恢复整理前的分组」 |
| 快速找文件 | 点击放大镜，输入名称、后缀或组名。Enter 打开，Ctrl + Enter 查看文件位置，Shift + Enter 找到图标，Esc 关闭 |
| 跟随桌面显隐 | 勾选「跟随桌面图标一起显隐」。双击空白处的手势由 CTM 等外部工具提供 |
| 登录时自动打开 | 给主程序创建快捷方式，按 Win + R，输入 `shell:startup`，把快捷方式放到打开的文件夹。删除该快捷方式即可取消 |
| 卸载 | 从托盘菜单退出，移除自己添加的启动快捷方式，再删除解压的程序文件夹 |

搜索覆盖个人桌面和公共桌面的第一层，以及已添加的外部入口。不会递归扫描子文件夹或建立全盘索引。若「文档」下存在「论文资料」文件夹，会显示对应的快捷入口。

<p align="center"><img src="docs/search.png" alt="输入组名查找桌面文件" width="580"></p>

## 本机配置与恢复

- 分组和布局保存在 `%LOCALAPPDATA%\QingXun\desktop-groups.xml`。首次整理前的备份名为 `desktop-groups.before-sort.xml`。这两个文件包含本机路径，请勿随代码上传。启动和恢复状态记录在同一目录的 `desktop-status.log`。
- 原生恢复进程位于 `shelf\edge\QingXun.DesktopWatch.exe`，请保持压缩包内的相对路径。主程序异常退出时，它会核对当前窗口和程序标记，再恢复由本程序接管的图标列表。
- 若辅助文件缺失或版本不匹配，程序使用托管恢复进程。无法建立恢复保护或无法完整识别桌面时，会保留原桌面。
- 本版本面向 Windows 11 x64，便携包没有代码签名。程序不修改壁纸、CTM 设置或系统启动配置。

## 从源码构建

使用 Windows x64、PowerShell 7 和 .NET Framework 4.x 自带的 64 位 C# 编译器，在仓库根目录执行以下命令。

~~~powershell
.\build.ps1 -Verify
.\test.ps1
~~~

默认可以仅用 C# 构建。要同时生成小型原生恢复进程，可先安装 Zig 0.13.0，再运行以下命令。

~~~powershell
.\build.ps1 -NativeWatch -Verify
.\test.ps1 -NativeWatch
~~~

`-Verify` 会读取本机桌面项目列表并在测试模式下执行检查。测试产生的状态和示意图位于 `shelf\edge\.test`。可选的 `.\test.ps1 -Stress` 使用当前布局，在屏幕外循环切换、显隐和搜索，记录资源占用。请在至少存在一个分组时运行。用 `.\shelf\edge\tests\RunSmooth.ps1` 可在屏幕外使用模拟数据测试悬停、切换和移动。`.\shelf\edge\tests\RunTabs.ps1` 的集成测试会读取本地配置与桌面条目，需要至少四个分组。

## 名字与图标

Rei 取自绫波丽的名字，图标上的两个零呼应她驾驶的零号机。冰蓝色和一抹红来自她的发色与眼睛。

![Rei 图标与零号机元素](docs/rei.png)

图标与上方横幅由 [tools/Brand.cs](tools/Brand.cs) 绘制，使用 Windows 自带字体。项目为独立开发的桌面工具，与动画官方无关联。
