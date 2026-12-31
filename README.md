# RealmDial · 灵狐修仙

拖动头像，给当前对话选思考强度。从炼气到道祖，11 个境界共用原应用的真实档位。

![炼气、炼虚和道祖三个境界的 Windows 主题渲染预览](docs/preview.png)

**[下载 Windows x64](https://github.com/wj19982021-dev/RealmDial/releases/latest/download/RealmDial-Windows-x64.exe)**　·　**[下载 macOS 通用版](https://github.com/wj19982021-dev/RealmDial/releases/latest/download/RealmDial-macOS-universal.zip)**　·　[可编辑主题包](https://github.com/wj19982021-dev/RealmDial/releases/latest/download/RealmDial-theme.zip)　·　[版本说明与校验值](https://github.com/wj19982021-dev/RealmDial/releases/latest)

## 第一次使用

1. **Windows 10 / 11 x64** 直接运行 EXE，在系统托盘找到灵狐。**macOS 12+** 解压后把应用放到「应用程序」，打开后点菜单栏「境 !」并允许辅助功能。详见 [Mac 安装说明](mac/README.md)。
2. 打开 Codex 的思考强度菜单，将鼠标移到原来的滑杆上。有足够空间时会展开人物和境界名。按住头像向左右拖动，松开后移出滑杆，核对原菜单里的强度。
3. 右键 Windows 托盘图标或点 Mac 菜单栏图标，可换配色、导入主题、重新识别或退出。退出后恢复原样。无需重启应用或电脑，也无需填写 API 密钥。

这是第三方桌面工具。在原控件上绘制一层鼠标可穿透的主题，没有独立的强度面板。应用自己处理拖动和键盘操作，原菜单显示的强度最准确。程序没有修改客户端文件或全局模型配置。

> **预览版**　Windows 程序未签名，Mac 使用临时签名，未经 Apple 公证。系统可能提示来源未知或阻止启动。请核对下载来源和校验值，保留系统安全设置，也可从下方源码构建。

## 哪个境界对应哪个档位

下表适用于具有六档思考强度的 GPT-6.3 Astra 菜单。右上角显示对应强度。拖动时显示目标，松手后以原生读数为准，头像会回到真实滑块的中心。比如从金丹拖到元婴，形象变化，强度仍为 Medium。

| 境界序号 | 修仙形象 | 原生强度 | 常见中文名 |
| --- | --- | --- | --- |
| 01、02 | 炼气、筑基 | Low | 低 / 轻度 |
| 03、04 | 金丹、元婴 | Medium | 中 / 标准 |
| 05、06 | 化神、炼虚 | High | 高 / 深度 |
| 07、08 | 合体、大乘 | XHigh | 极高 |
| 09、10 | 渡劫、真仙 | Max | 最高 |
| 11 | 道祖 | Ultra | Ultra |

如果菜单另有独立的 Persistent 按钮，继续由原应用提供。主题不解锁新档位，也不改变计费规则。

## 兼容范围

| 客户端 | 当前范围 |
| --- | --- |
| Windows 版 Codex | Microsoft Store 版的 GPT-6.3 Astra 六档菜单，要求中英文辅助功能标签匹配。 |
| macOS 版 Codex / ChatGPT | 预览适配。要求系统辅助功能能读到对应的强度控件和档位说明，尚未在真实 Mac 对话验证。 |
| ZCode 桌面版 | 实验适配。只响应标明思考强度的 2–9 档整数滑杆，按原生档数分配 11 幅形象。[识别规则](docs/zcode.md) |
| Gemini 网页版 | 当前未接入。可以复用主题，但网页的模式菜单需要单独适配。 |

图中是内置渲染器输出的预览。自动化测试覆盖图集、位置和标签解析，不能代替真实会话验收。客户端升级、更换模型、语言差异和系统权限都可能影响识别。找不到控件时保留原生界面。

**只看到原滑杆时**，先检查是否有其他同类皮肤正在运行。退出重复的皮肤，打开强度菜单，把鼠标放到滑杆中部。可从托盘或菜单栏选「重新识别滑杆」，Windows 也可以再双击一次程序。若仍无法识别，可反馈系统版本、客户端版本、界面语言及隐去个人信息的菜单截图。

## 自己换形象

内置玄金和玉青两种配色。下载并解压[主题包](https://github.com/wj19982021-dev/RealmDial/releases/latest/download/RealmDial-theme.zip)，修改 [theme.json](assets/theme.json) 的 11 个境界名，替换同目录的 4 列 × 3 行 PNG，再导入 JSON。图片和文字可以单独改，不用重新编译。[制作说明](docs/themes.md) · [灵狐图集](assets/cultivation.png) · [图像生成说明](assets/art-direction.md)

## 本地数据与构建

- 只对匹配的前台应用识别控件。工具不截图、不发送按键、不保存聊天内容、不联网。Windows 在 `%LOCALAPPDATA%\RealmDial\settings.txt` 记住配色和本地主题路径，Mac 保存配色，外部主题仅在本次运行生效。
- Windows 使用系统自带的 64 位 .NET Framework 4.8 和 PowerShell，在仓库根目录执行 `.\build.ps1`。可加 `-Preview` 重新生成上方预览图。
- macOS 使用 Xcode Command Line Tools，执行 `bash mac/build.sh`。两个脚本都会执行离线自检并将成品放入 `dist/`。
- 主题与宿主适配分离。Windows 的 [Scale.cs](src/Scale.cs) 负责档位映射，[PassiveSkin.cs](src/PassiveSkin.cs) 和 [ZCodeAdapter.cs](src/ZCodeAdapter.cs) 负责控件识别。Mac 对应实现见 [RealmDial.m](mac/RealmDial.m)。
