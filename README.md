<div align="center">

# ⚡ 阿杰 · CorelDRAW JSON 插件生态（ajie-cdr）

### 自己的插件，自己写 —— 99% 的代码由 AI 编写

[![官网 cdrai.top](https://img.shields.io/badge/官网-cdrai.top-38bdf8?style=for-the-badge)](https://cdrai.top)
[![License: MIT](https://img.shields.io/badge/License-MIT-2563eb?style=for-the-badge)](LICENSE)
[![Runtime](https://img.shields.io/badge/运行时-v1.27-1d4ed8?style=for-the-badge)](#)
[![CorelDRAW](https://img.shields.io/badge/CorelDRAW-2025%20%2F%202026-0ea5e9?style=for-the-badge)](#)

**把一份知识库丢给任何能聊天的 AI，说出你想要的功能，就能一键拿回可直接拖进 CorelDRAW 运行的插件。**
**不懂 C#？不懂 WPF？不懂代码？都没关系。AI 写 99%，你只出 1% 的创意。**

[🌐 访问官网](https://cdrai.top) · [🧠 下载 AI 知识库](knowledge-base/知识库_阿杰JSON专版_v1.22_20261223.md) · [📦 23 款成品插件](plugins/) · [📝 使用文档](plugins/docs/)

</div>

---

## 💿 直接下载安装包（推荐）

不用编译、不用配置环境，直接到 **[GitHub Releases 页面](https://github.com/jintianjie/ajie-cdr/releases/tag/v1.27)** 下载：

- **一键安装器**：`cdrai-ajie-v1.27-setup.exe`（双击自动安装到 CDR）
- **完整绿色包**：`cdrai-ajie-v1.27-full.zip`（含运行时 + 宿主 + 23 款插件，解压到 `Programs64\Addons`）
- **AI 知识库**：`ajie-knowledge-base.md`（丢给任意聊天 AI 即可开始写插件）

> 以上发布包均已移除个人云存储密钥，可放心下载与分发。也可以直接访问官网 **[cdrai.top](https://cdrai.top)** 下载。

---

## ✨ 为什么它能做到「不懂代码也能写插件」？

传统 CorelDRAW 插件需要 Visual Studio、COM 互操作、签名与注册、复杂的 VGCore 对象模型知识，门槛极高。
而 **阿杰 JSON 插件（路线 A）** 把开发压缩到了极简：

- **1 个插件 = 1 个 JSON 文件**：只有三个键 —— `名称`、`xaml代码`、`xaml.cs代码`。
- **运行时内存编译**：`ajie.dll` 用 CodeDom 以 **C# 5** 内存编译代码，`XamlReader` 直接加载 WPF 界面。
- **薄 SDK 抹平坑点**：`ajie.PluginHost` / `ajie.Ui` / `ajie.Cfg` / `ajie.Log` + 内置进度窗，不用再手写繁琐模板。
- **知识库专治 AI 幻觉**：127KB 单文件自包含知识库，写死了 VGCore API 真值、枚举值、导出 `Finish()` 规范、24 条 XAML 避坑、8 条框架校验规则。AI 照着写，成功率极高。

---

## 🚀 三步拥有你自己的插件

1. **下载知识库**：下载本仓库 [`knowledge-base/知识库_阿杰JSON专版_v1.22_20261223.md`](knowledge-base/知识库_阿杰JSON专版_v1.22_20261223.md)（文件名沿用 v1.22，内容已对齐 v1.27 运行时）。
2. **丢给任意聊天 AI**：把 `.md` 文件上传给 DeepSeek、Kimi、豆包、腾讯元宝、ChatGPT、Claude 等任意 AI，然后大白话说需求，例如：
   > *"帮我写一个批量加外框插件，可以调边距(mm)和描边颜色，支持选中对象或当前页，记住上次输入。"*
3. **保存并导入 CDR**：把 AI 返回的三键 JSON 保存为 `我的插件.json`（UTF-8 编码），放进：
   ```text
   C:\Program Files\Corel\CorelDRAW Graphics Suite\27\Programs64\Addons\ajie\orc\ai\
   ```
   或用工具箱自带的 **📂 插件导入** 直接拖入即可运行。

详细图文步骤与报错修复话术请访问官网 **[cdrai.top](https://cdrai.top)** 的「文档中心」。

---

## 📦 开箱即用的 23 款 AI 插件

仓库 `plugins/` 目录内置了 23 个已经清洗并统一为规范三键裸 JSON 的插件，每个插件在 `plugins/docs/` 都有配套 `.md` 说明书：

| 分类 | 代表插件 |
|---|---|
| 排版与效率 | 对齐排版、统一尺寸、增加外框、批量分页网格排版、新建方框、解锁对象 |
| 生产与标签 | 巡边切割SMC、对齐排版·巡边切割（一体化合并版）、编号圆、新建方框、3d建模 |
| 色彩与图像 | 色彩补偿助手（印刷校色多轮迭代）、一键PS（PS 保存自动同步回 CDR）、离线OCR（本地 PaddleOCR 坐标还原）、透视矫正、查找颜色 |
| 文字与文本 | 文本深度处理（属性复制粘贴、美术字↔段落互转、合并文本、中英文字体统一） |
| 生态与协作 | 插件导入、插件管家、互传（局域网发文件）、插件局域网同步、🌐 cdrai.top 云端插件市场（官方新版下载器） |

### 🌐 官方云端插件市场（新版 v2.0.2，已替代旧七牛下载器）
- 插件源码：[src/plugins/cloud-market/](src/plugins/cloud-market/)（`market_xaml.xml` + `market_code.cs` + 独立编译脚本 `build_plugin.py`）
- 成品 JSON：`plugins/20261226_180000_000001_云端插件市场.json`（可直接拖入阿杰「插件导入」或放入 `orc/ai`）
- 市场接口：`https://cdrai.top/market/index.json`（内置 22 个云端插件，主源 `cdrai.top`，失败自动切 Azure 官方镜像）
- 特性：一键安装约 1.5 秒免重启进工具栏、SHA256 校验、本地版本比对、右侧 .md 说明书实时预览、更新自动备份、移除进备份目录不硬删。
- 自行编译：`python src/plugins/cloud-market/build_plugin.py`（生成 `out/云端插件市场.json`）

> 🔐 **密钥安全说明**：开源仓库与发布包中的七牛插件上传器已清空硬编码的 `DefaultAk` / `DefaultSk`，不再附带任何私人云配置。如需使用上传功能，请在插件面板中填写你自己的七牛云密钥。

---

## 🏗 仓库结构与自行编译

```text
ajie-cdr/
├── knowledge-base/      # AI 写插件核心知识库 + 机械直角暗黑钛金皮肤图标要点
├── src/
│   ├── runtime/         # ajie.dll 源码（AjieRuntime.cs / AjieSdk.cs / AjieProgress.cs + build_ajie.py）
│   ├── host/            # AjieHost.dll 源码（HostControl / PluginEditor / SettingsWindow 等 + build_host.py）
│   └── plugins/cloud-market/ # 官方云端市场下载器源码（market_xaml.xml / market_code.cs / build_plugin.py）
├── plugins/             # 23 个内置插件 + 云端市场下载器 JSON（形态 A 三键裸 JSON）
│   └── docs/            # 每个插件的 Markdown 使用说明
└── tools/
    └── deploy_local.py  # 编译后自动探测并部署 DLL 到本机 Addons\ajie
```

### 编译依赖
- Windows + .NET Framework 4.8（自带 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` 编译器即可，**不需要 Visual Studio**）
- 本机已安装 CorelDRAW 2025（v26）或 2026（v27）及 Newtonsoft.Json.dll（随完整包附带）

```bash
# 编译运行时（会自动搜索 C:\Program Files\Corel 下的 Newtonsoft.Json.dll）
python src/runtime/build_ajie.py

# 编译宿主
python src/host/build_host.py

# 完全退出 CorelDRAW 后部署到本机
python tools/deploy_local.py
```

---

## 🤝 参与共建

- 觉得好用请点右上角 **⭐ Star**！
- 用知识库写出了好用的插件？欢迎提交 **Pull Request**：把 `.json` 放到 `plugins/`，把 `.md` 说明书放到 `plugins/docs/`。
- 提新功能需求 / 报错反馈：请直接开 **Issues**，报错时附带 `ajie.Ui.Error` 自动复制的报错报告最容易定位。

## 📄 开源协议

本项目采用 [MIT License](LICENSE)，可自由使用、修改、分发与商用。官网域名：**cdrai.top**，作者：**晋天杰**。
