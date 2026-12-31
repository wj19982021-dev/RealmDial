# RealmDial · macOS 预览版

适用于 macOS 12 及以上版本，包含 Apple 芯片和 Intel 两种架构。**尚未在 Mac 上实测与聊天应用的联动。** 即使构建自检通过，具体版本的应用也可能不向辅助功能公开所需控件。

## 安装和使用

1. 解压 `RealmDial-macOS-universal.zip`，将 `RealmDial.app` 放到「应用程序」里再打开。此包使用本地临时签名（ad hoc），没有 Developer ID 签名，也未经过 [Apple 公证](https://developer.apple.com/documentation/security/notarizing-macos-software-before-distribution)。如果系统拒绝打开，请保留系统安全设置，核对来源后可自行从源码构建。
2. 点击菜单栏的「境 !」，选择「允许辅助功能以显示滑杆…」。由你在系统设置的「隐私与安全性 → 辅助功能」中决定是否允许 RealmDial。macOS 12 对应「系统偏好设置 → 安全性与隐私 → 隐私 → 辅助功能」。授权生效后感叹号消失。升级后若权限失效，请在系统设置中重新确认。
3. 回到 Codex 或 ChatGPT 桌面版，打开原有的思考强度菜单，将鼠标移到滑杆上。识别成功时，原位置会显示小头像和轨道，屏幕上方空间足够时展开大图。拖动后请以应用自己的强度文字为准。
4. 如果只看到原滑杆，检查菜单栏是否显示「境 !」或「境 Ⅱ」，按需授权或恢复显示，再选择「重新识别滑杆」并回到原应用。菜单里也可以切换玉青、玄金配色，或退出。退出后可随时在系统设置中撤销权限。

## 控件识别

显示层[穿透鼠标事件](https://developer.apple.com/documentation/appkit/nswindow/ignoresmouseevents)，拖动、点击和键盘操作都由原应用处理。只在前台应用符合名单时查询指针附近、上次命中位置或焦点处的辅助功能控件。不会模拟输入、写入辅助功能属性、截屏、保存聊天内容或联网。辅助功能授权由 [macOS 管理](https://developer.apple.com/documentation/applicationservices/1459186-axisprocesstrustedwithoptions)。

Codex / ChatGPT 适配器要求原控件提供中英文强度名称，以及可核对的 GPT-6.3 Astra 档位说明。若另有第七项 Persistent，保留给原应用。ZCode 适配器只识别带有 Effort、Reasoning effort 或思考强度名称、从 0 起算、共 2 至 9 档的原生辅助功能滑杆。无相应信息时自动隐藏。当前没有 Gemini 网页版适配器。

| 境界 | GPT-6.3 Astra 原生强度 |
| --- | --- |
| 炼气、筑基 | Low |
| 金丹、元婴 | Medium |
| 化神、炼虚 | High |
| 合体、大乘 | XHigh |
| 渡劫、真仙 | Max |
| 道祖 | Ultra |

同档内的两种形象共享一个实际强度。松开后，只在原应用读回的档位相符时保留所选形象。键盘操作可直接改变原生档位。

## 换一套形象

将以下内容保存为 UTF-8 编码的 `theme.json`，与自己的 `cultivation.png` 放在同一目录，选择「载入主题 JSON…」。配色会保留，外部主题仅在本次运行中生效。

```json
{
  "name": "灵狐修仙",
  "stages": ["炼气", "筑基", "金丹", "元婴", "化神", "炼虚", "合体", "大乘", "渡劫", "真仙", "道祖"],
  "image": "cultivation.png"
}
```

- JSON 最多 16 KiB，仅包含示例中的三个字段。主题名最长 32 个 UTF-16 代码单元，每个境界名最长 8 个，不能空白或包含控制字符、换行及 `&`。
- PNG 从左到右、从上到下排成 4 列 3 行，前 11 格是境界，外部图集的最后一格留空即可。推荐 1448 × 1086，宽 512 至 4096、高 384 至 3072，宽高比在 1 到 5/3 之间，文件不超过 16 MiB。
- 图片须为同一目录中的普通 PNG 文件，不使用网址、路径或符号链接。内置图集的第 12 格用作菜单图标。

## 从源码构建

在安装了 Xcode Command Line Tools 的 Mac 上，从仓库根目录运行以下命令。

```bash
bash mac/build.sh
```

产物位于 `dist/RealmDial-macOS-universal.zip`。脚本使用系统框架编译两个架构，检查 [通用二进制](https://developer.apple.com/documentation/apple-silicon/building-a-universal-macos-binary) 和本地签名，执行 `--self-test`，再验证解压后的可执行权限和签名。自检覆盖内置图集、中英文档位识别、错误输入和 88 个刻度位置，无需辅助功能授权。

实机验收时，分别检查菜单打开与关闭、切换应用、多显示器边界、相邻同强度与跨强度拖动、外部主题导入、暂停和退出。若目标应用没有公开匹配的滑杆，原控件应保持可用。
