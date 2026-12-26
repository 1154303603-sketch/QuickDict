# 组件管理与更新

打开「设置 → 通用 → 组件管理」。词典查询和 Windows 朗读可直接使用。要增加其他功能，只需安装对应的组件。

## 独立下载

| 功能 | 组件包 | 还需要什么 |
| --- | --- | --- |
| OPUS-MT 离线翻译 | [translation.qdpkg](https://github.com/miyabizzz/QuickDict-Components/releases/latest/download/translation.qdpkg) | 共享运行库 |
| Edge 在线语音 | [voice.qdpkg](https://github.com/miyabizzz/QuickDict-Components/releases/latest/download/voice.qdpkg) | 共享运行库 |
| RapidOCR 截图识别 | [ocr.qdpkg](https://github.com/miyabizzz/QuickDict-Components/releases/latest/download/ocr.qdpkg) | 独立安装，装好后在截图识别设置中选择 |
| Hy 1.5 离线翻译 | [hy.qdpkg](https://github.com/miyabizzz/QuickDict-Components/releases/latest/download/hy.qdpkg) | 另需匹配的 GGUF 模型，见下文 |

共享运行库只需安装一次。手动下载时，把 [runtime.qdpkg](https://github.com/miyabizzz/QuickDict-Components/releases/latest/download/runtime.qdpkg) 与需要它的组件包放在一起。也可在[组件仓库](https://github.com/miyabizzz/QuickDict-Components/releases/latest)查看全部附件。

## 在程序中安装

- 单独安装时，点对应组件旁的「安装」。程序会优先查找安装目录下的 `Components` 文件夹，缺少的组件再联网下载。
- 「安装缺少的基础组件」只补齐共享运行库、OPUS-MT 和 Edge 在线语音。RapidOCR 和 Hy 1.5 需要分别安装，更新主程序也不会自动下载它们。
- 下载任务可以排队。已安装的组件可单独「检查更新」或「卸载」。卸载会保留个人设置。要卸载共享运行库，先卸载依赖它的组件。

## 在电脑之间转移组件 {#transfer}

1. **导出。** 在联网电脑上装好需要的组件。使用 Hy 时，先按[引擎安装说明](./engines#下载并启用)确认模型许可并完成下载。点击「导出已安装」，选择一个空文件夹。
2. **复制。** 把整个导出文件夹复制到目标电脑。Hy 的模型和组件包会分别导出，请保留原文件名和目录关系。
3. **导入。** 在目标电脑上打开「组件管理 → 本地导入」，可多选 `.qdpkg`。程序会从同一目录查找共享运行库或配套模型。选择 Hy 时点选 `hy.qdpkg`，不用选 GGUF 文件。
4. **确认。** 回到「设置 → 翻译」，在「离线翻译引擎」或「截图识别」里选中刚装好的引擎。

::: tip 为什么只下载 hy.qdpkg 仍提示缺文件？
组件包不包含完整模型。把安装提示中指定的 GGUF 文件与 `hy.qdpkg` 放在同一目录，使用与组件匹配的版本。重命名其他模型无法通过校验。建议从安装成功的电脑整套导出。
:::

## 更新主程序

在「通用 → 软件更新」检查版本。自动更新开启时，程序在后台下载，等设置、查词和翻译窗口关闭或收起后再安装并重启。关闭自动更新仍会检查版本，是否安装由你决定。

## 离线更新

在「软件更新 → 导入更新包」选择版本更高且格式兼容的[官方便携 ZIP](./start#下载便携版)。等待签名验证通过后确认并关闭设置。

旧版没有导入入口时，从托盘退出程序，备份原目录，再把新版完整解压到原目录。组件单独更新。
