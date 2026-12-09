# 桌面客户端 HTML 与通知、更新弹窗预览规范

本文供 Node.js / Worker 管理台实现客户端近似预览使用，依据当前仓库 `Firefly/Firefly.Desktop` 的 Avalonia 实现整理，两套后端共用。它不代表 Android 或旧 WPF 界面的渲染行为。

客户端以原生控件渲染有限的 HTML 子集。浏览器默认段落边距、标题字号、列表缩进、图片大小和换行都可能不同。管理台在浏览器中先归一化内容，再根据预览模式设置弹窗容器。

## 1. 数据字段与预览模式

| 模式 | 正文来源 | 标题 / 操作 | 位置与主题 |
| --- | --- | --- | --- |
| 普通通知 | `data.notice.content` | 标题为 `notice.title`，空标题回退“通知”；按钮“知道啦” | 主窗口右上角，跟随客户端主题 |
| PC 可选更新 | `data.pcAppUpdate.changelog`，`force=false` | “发现流萤加速器新版本 {版本}”；按钮“关闭”“前往下载” | 主窗口右上角，跟随客户端主题 |
| PC 强制更新 | `data.pcAppUpdate.changelog`，`force=true` | “必须更新流萤加速器 {版本}”；固定提示、状态文字和更新按钮 | 窗口中央模态层，卡片内部固定浅色 |

字段来自 `GET /api/v2/bootstrap` 的 `data`。PC 客户端只选择 `pcAppUpdate`，不使用移动端 `appUpdate`。是否实际弹出还受启用状态、版本比较和更新配置有效性影响；预览模式可以直接选择。

`notice.title`、版本名称、固定提示、按钮文字均为普通文字，不解释 HTML。仅上述正文进入富文本渲染器。后端分别将 `notice.content`、`changelog` 截至 16,384 个 JavaScript 字符串代码单元；`notice.title` 上限 200，`versionName` 上限 64。

## 2. 尺寸、布局与交互

### 2.1 单位和字体

尺寸均为 Avalonia 逻辑像素（DIP）。网页在 100% 缩放时可用 CSS px 近似；Windows 150% 缩放下，310 DIP 约占 465 个物理像素，不应把这个缩放系数乘进正文排版。

默认 Semi 主题文字字号为 14，客户端默认字体为内置 **Noto Sans SC**，并有平台符号 / Emoji 回退。用户可以调整字体和界面字号；设置页提供 8–20 的字号选项。未声明字号的正文、普通通知标题和按钮并非永远固定 14。预览最好提供“客户端基准字号”和字体选项，缺省采用 Noto Sans SC、14px。

正文没有固定 `line-height`，依赖字体度量。当前字体 / 14px 的实测普通单行高度约 19 DIP，仅供校准；不要把后台现有 `line-height:1.65` 当成客户端参数。HTML 标题、显式字号以及强制更新标题另有固定值。

### 2.2 决定正文排版的业务容器参数

| 参数 | 普通通知 | PC 可选更新 | PC 强制更新 |
| --- | --- | --- | --- |
| 标题、滚动区、操作区所在内容列宽度 | **340** | **340** | **460** |
| 内容列另设的最大宽度 | 无 | 无 | 560；不等于默认宽度 |
| HTML 正文根容器宽度 / 最大宽度 | **310 / 310** | **310 / 310** | **440 / 440** |
| 正文滚动区最大高度 | **320** | **320** | **360** |
| 正文水平滚动 | 禁用 | 禁用 | 禁用 |
| 正文垂直滚动 | 超高时自动出现 | 超高时自动出现 | 超高时自动出现 |
| 内容列各块间距 | 8 | 8 | 12 |
| 标题字重 | 600（SemiBold） | 600（SemiBold） | 700（Bold） |
| 标题字号 | 继承界面字号 | 继承界面字号 | 20 |
| 标题换行 | 允许 | 允许 | 允许 |
| 操作区 | 单按钮靠右 | 横向靠右，按钮间距 8 | 单按钮靠右 |

**340 是内容列宽度，310 才是普通通知 / 可选更新的 HTML 排版宽度。** 强制更新对应为 460 和 440。不要把正文铺满管理台或整个弹窗外壳。

固定宽度的正文默认在滚动视口中水平居中。无滚动条时，340 宽视口中的 310 宽正文实测左右各留 15；强制更新的 460 / 440 对应各 10。出现滚动条后，可用视口宽度受主题滚动条占位影响。

正文高度随内容增长，达到上限后只滚动正文；标题、固定提醒、底部按钮不进入正文滚动区。320 / 360 只是正文高度上限，不能作为整张弹窗的固定高度。空更新说明不创建正文滚动区，普通通知则始终创建该区。

### 2.3 右上角通知外壳

客户端使用 `WindowNotificationManager`，位置为右上角，`MaxItems=3`。普通通知和更新提示都以 `TimeSpan.Zero` 显示，不按普通短提示超时自动消失；关闭或对应操作可移除卡片。同类新通知会替换旧内容，也仍受通知数量上限的队列淘汰影响。

下表对仓库锁定的 **Semi.Avalonia 12.1.0.1** 模板进行无界面布局测量得到，属于主题外壳参数，不是业务代码的 `Width=340`：

| 外壳项目 | 当前模板值 |
| --- | --- |
| 可见背景卡片宽度 | **406** |
| 含主题四周留白的通知项宽度 | **422** |
| 主题外侧留白 | 四周各 8 |
| 内层边框占位 | 四周各 1；当前边框画刷为空，不能按实线颜色推断 |
| 内边距 | 上 16、右 12、下 16、左 20 |
| 左侧信息图标区域 | 宽 20；图标与业务内容之间再留 12 |
| 背景圆角 | 6 |
| 浅色背景 / 默认文字 | `#FFFFFF` / `#1C1F23` |
| 深色背景 / 默认文字 | `#43444A` / `#F9F9F9` |

宽度关系：`406 = 1 + 20 + 20 + 12 + 340 + 12 + 1`；再加左右各 8 得 422。406 和 422 都不是 HTML 正文宽度。

当前浅色阴影近似 `0 0 1px rgba(0,0,0,.29), 0 4px 14px rgba(0,0,0,.102)`；深色近似 `inset 0 0 0 1px rgba(255,255,255,.102), 0 4px 14px rgba(0,0,0,.25)`。阴影、动画、按钮外观受主题模板影响。

默认主题下操作按钮高约 32、左右内边距各 12；“知道啦”在默认字体 / 14px 下实测宽约 68。字体和本地化会改变文字宽度，不应把 68 写死为所有按钮的宽度。

### 2.4 强制更新卡片

| 参数 | 值 |
| --- | --- |
| 位置 | 主窗口中央，水平 / 垂直居中 |
| 内容列 | 宽 460、最大宽 560、块间距 12 |
| 外边框 | 最大宽 620、内边距 24、边框宽 1、圆角 12 |
| 默认实际卡片宽度 | 约 **510**：`460 + 24×2 + 1×2`；620 只是最大值 |
| 背景 / 边框色 | 白色 / `rgba(0,0,0,0.15686)`，边框约 15.7% 不透明黑色 |
| 标题 | 20px、700，允许换行 |
| 固定提醒 | “当前版本已停止使用，请完成更新后继续。此窗口不能关闭。”；OrangeRed（`#FF4500`） |
| HTML 正文 | 宽 440、最大高 360 |
| 状态文字 | 继承界面字号、允许换行；配置或打开下载失败时使用 OrangeRed |
| 下载按钮 | 靠右；初始“立即更新”，打开后可变为“重新打开下载页面” |

卡片包在 `ThemeVariantScope(Light)` 中，即使主界面为深色，正文和 `mark` 仍取浅色分支。外层 DialogHost 遮罩、背景和阴影使用 Semi 动态资源；遮罩资源 `SemiColorOverlayBackground` 当前为 `#16161A`，最终透明度和合成效果还受 DialogHost 模板控制，不能把资源颜色直接当成最终遮罩像素。

该窗口不允许点击遮罩关闭，关闭请求会被取消，也没有普通“关闭”按钮。总高度随标题、正文、提示、按钮变化，没有固定总高度。620 / 560 是最大值，不是默认尺寸，也不代表已有完整的窄屏自适应保证。

## 3. 支持的 HTML 元素

| 元素 | 客户端效果 | 预览要点 |
| --- | --- | --- |
| `p`、`div`、`section`、`article`、`header`、`footer` | 开始 / 结束时分段 | 统一按正文块排版，无浏览器默认段落 margin |
| `br` | 结束当前文字行 / 段 | 连续 `br` 不累计空白行，空段落不额外撑高 |
| `h1` | 22px、700 | 无浏览器默认大段上下 margin |
| `h2` | 20px、700 | 同上 |
| `h3` | 18px、700 | 同上 |
| `h4`、`h5`、`h6` | 16px、700 | 三者在客户端相同 |
| `b`、`strong` | 700 字重 | 不改变字号 |
| `i`、`em` | 斜体 | 不改变字号 |
| `u`、`ins` | 下划线 | 可与删除线同时存在 |
| `s`、`strike`、`del` | 删除线 | 同上 |
| `span` | 承载白名单内联样式 | 本身不换行 |
| `code`、`kbd` | Consolas 等宽字体、半透明灰蓝背景 | 无额外 padding、边框、圆角 |
| `pre` | 同上，保留原始空白和换行 | 仍按正文宽度换行，无水平滚动 |
| `blockquote` | 独立段落，前置粗体 `❯ ` | 无默认左侧竖线、40px 缩进、灰色卡片 |
| `ul`、`ol`、`li` | 无序列表、数字列表、基本嵌套 | 详见下一节 |
| `hr` | 真正的水平细分隔线 | 高 1、上下各 3，颜色跟随主题 |
| `mark` | 背景和文字高亮 | 使用本文主题配色 |
| `a` | 可点击文字，支持图片链接 | 悬停显示有效地址，点击交给系统打开 |
| `img` | 独立图片块或替代文字 | 不按浏览器默认行内图片排版 |

普通文字先解码 HTML 实体，再把连续空白折叠为一个空格，并去掉行首空白；`pre` 不执行空白折叠。不要依赖多个空格、源码空行或 `&nbsp;` 精确排版。

文字与嵌套样式共用一个原生段落流，跨 `span`、粗体、斜体等接续和换行。链接以可点击原生内联控件承载，跨行断点可能与浏览器普通 `<a>` 有小差异。

### 3.1 列表

- `ol` 默认从 1 开始，`start` 支持带符号的 32 位整数；0、负数有效，非法值回退 1。内部递增使用更宽的整数，达到 `2147483647` 后不会立刻溢出。
- `li value` 可重设当前编号，后续项目继续递增。
- 数字标记固定为 `数字.`，无序标记固定为 `•`；不解释 `type`、`reversed`、CSS `list-style-*`。
- 每层独立计数，内层结束后恢复外层编号。基本的省略 `</li>` 写法可以处理，仍建议输出完整闭合标签。
- 项目分两列：标记列最小宽 **20**，右侧间距 **6**，正文占剩余宽度。宽编号会扩大标记列；长内容从正文列换行，不回到编号左侧。
- 项目垂直间距 **3**；正文 / 嵌套块通用间距 **4**。每深入一层，正文名义最大宽再减 26，实际宽度还受标记列约束。
- 标记使用进入 `li` 前的继承样式；`li style` 随后作用于正文。需要编号与正文字号一致时，将字号写在 `ol` / `ul` 上。

### 3.2 分隔线和主题色

通用正文块间距为 **4**。`hr` 自身高 **1**、上下 margin 各 **3**，还叠加父容器块间距，不是完全无间隔的 1px 线。

| 项目 | 浅色 | 深色 |
| --- | --- | --- |
| `hr` | `#D1D5DB` | `#59616D` |
| `mark` 背景 | `#FFF0A3` | `#665214` |
| `mark` 默认文字 | `#5C4400` | `#FFF2B3` |
| 普通链接默认文字 | DodgerBlue，`#1E90FF` | 同左 |
| `code` / `pre` 背景 | `rgba(100,116,139,0.12549)` | 同左，透出不同底色 |

代码在所在元素 `ActualThemeVariant == Dark` 时取深色分支，并监听主题变化。强制更新浅色作用域优先于主界面深色设置。自定义命名主题不能只凭浏览器 `prefers-color-scheme` 推断；当前不等于 `Dark` 的变体取浅色配色分支。

若已显式声明 `color`，`mark` 保留这个文字颜色，仅切换背景。背景优先级为 `mark` 高于 `code` / `pre`；文字优先级为显式 `color`、`mark` 默认色、链接默认色、普通继承色。

## 4. CSS 白名单和换算

### 4.1 文本样式

以下属性可用于 `span` 等文本容器，也会在常见标题、段落、链接等经过格式处理的标签上读取。`img` 单独读取尺寸，`br` / `hr` 不读取这些文字样式。

| 属性 | 支持值和规则 |
| --- | --- |
| `font-size` | 非负数；无单位、`px`、`pt`、`em`、`rem`、`%`；换算后限制为 **10–32** |
| `font-weight` | `normal=400`、`bold=700`；`bolder` 为当前值 +300、上限 900；`lighter` 为当前值 −300、下限 100；整数限制到 100–900 |
| `font-style` | `normal`、`italic`、`oblique`；后两者都显示为斜体 |
| `text-decoration`、`text-decoration-line` | 识别 `underline`、`line-through`，可同时写；`none` 清除二者；不模拟彩色、波浪、加粗装饰线 |
| `color` | 使用 `Avalonia.Color.TryParse`；建议六位 `#RRGGBB` 或常见颜色名 |

| 字号输入 | 客户端换算 |
| --- | --- |
| `18`、`18px` | 18 |
| `12pt` | `12 × 96 / 72 = 16` |
| `1.5em`、`150%` | 父级 HTML 已声明字号 ×1.5；无声明时以 **14** 为基数 |
| `1.5rem` | 固定以 **14** 为基数，即 21，不跟随浏览器根字号 |
| `0`、`1px` | 限制到 10 |
| `999px` | 限制到 32 |
| 负数、NaN、Infinity、`calc(...)` 等 | 忽略，保留原样式 |

这里的 14 是渲染器相对字号常量，可能不同于用户当前界面字号；直接采用浏览器原生 `em` / `rem` 运算不一定一致。

声明用分号分隔，以每条第一个冒号区分属性和值；属性名不区分大小写，紧凑写法 `font-size:18px;font-weight:700;text-decoration:underline` 有效。同名属性采用最后一个非空值，嵌套结束后恢复父级样式。

不解释 CSS 类、选择器、外部样式表、`!important`、自定义变量、`var()`、`calc()`、渐变、`font` 简写。`margin`、`padding`、`line-height`、`letter-spacing`、`text-align`、`background`、`background-color`、`display`、`position`、`border`、文本上的 `width` / `height` 等不生效。

Avalonia 带透明度十六进制颜色可采用 **`#AARRGGBB`**，不同于浏览器常见 **`#RRGGBBAA`**。后台允许这种输入时需显式转换；未实现转换时，优先限定六位颜色输入。

### 4.2 图片尺寸和占位

图片等比缩放。`width` / `height` 属性及内联 CSS 同名属性表示**尺寸上界**，并非强行拉伸为精确矩形；`width=240 height=120` 表示不超过 240×120，比例不符时实际更小。

| 项目 | 规则 |
| --- | --- |
| 宽度硬上限 | `min(300, 当前正文流名义宽度)`，父列更窄时继续收缩 |
| 高度硬上限 | 220 |
| 无单位数字 / `px` | 直接作为上界，再应用硬上限 |
| `width:50%` | 当前图片宽度硬上限的 50%，普通正文中为 150 |
| `height:50%` | 高度硬上限 220 的 50%，即 110，不是父元素高度一半 |
| CSS 与 HTML 属性同时存在 | `style` 同名非空值优先 |
| `auto`、无效值、0、负数 | 不额外约束，仍保留硬上限 |
| 其他单位 | 复用长度解析；`pt` 按 96/72，`em` 以该维度硬上限为基数，`rem` 以 14 为基数。图片建议仅开放数字、px、% |

`width="80" style="width:auto"` 不会回退为 80，而只保留默认上限。图片样式中的 `max-width`、`max-height`、`object-fit`、`float` 等不读取。

图片为靠左的独立块，无环绕排版。解码目标宽度 600 是解码控制参数，不是显示宽度。显示仍遵守上限，不保证浏览器原始小图尺寸，也不承诺 GIF / WebP 动画播放。

`alt` 解码实体后，作为占位、失败替代文字，以及可用图片的辅助名称和悬停提示：

| 情况 | 有 `alt` | 无 `alt` |
| --- | --- | --- |
| 正在加载 | 显示 `alt` | “图片加载中…” |
| 来源为空 / 不允许 | 显示 `alt` | “图片无法显示” |
| 下载 / 解码失败 | 显示 `alt` | “图片加载失败” |
| 加载成功 | 显示图片，隐藏占位 | 同左 |

占位文字斜体、可换行；加载 / 解码路径的占位为灰色。网页预览不应只保留一个破图图标。

## 5. 地址、资源限制与不支持的内容

### 5.1 地址

相对地址基准是客户端 `ConstItem.FireflyApiUrl`，为空时用构建注入的默认后端地址；只有有效 HTTPS 基准才传入渲染器。它不是管理台地址或更新包下载地址。预览部署在其他域名时，需显式传入目标后端基准，不应依赖 iframe 隐式基准。

以 `https://api.example/` 为例：

| 输入 | 结果 |
| --- | --- |
| `/releases/notes` | `https://api.example/releases/notes` |
| `images/update.png` | `https://api.example/images/update.png` |
| `//cdn.example/image.png` | `https://cdn.example/image.png` |
| `https://downloads.example/setup` | 保持绝对地址 |

`../`、查询参数和片段按 URI 规则解析，属性中的 `&amp;` 等先解码。无有效基准时，不能解析的相对文字链接只保留文字，图片进入替代文字路径。

文字链接允许 HTTP、HTTPS、mailto，不允许 `javascript:`、`data:`、`file:` 等。`target`、`download`、事件属性不执行，不在客户端嵌入网页。图片只允许 HTTPS，以及 PNG / JPEG / GIF / WebP / BMP 的 `data:image/...;base64,...`；不支持 HTTP 图片、SVG data URI、本地路径、`blob:`。

HTTPS 图片请求超时 **10 秒**，载荷上限 **5 MiB**，要求成功状态码、`image/*` 响应类型，且重定向后最终地址仍为 HTTPS。Base64 图片解码后也不超过 5 MiB；正文 16,384 字符限制独立存在，大图通常应使用 HTTPS 地址。

### 5.2 其他标签

- 忽略 HTML 注释；成对的 `script`、`style`、`iframe`、`object`、`embed` 块会整块删除。这是有限渲染器，不应把该正则当成通用网页 HTML 清洗器。
- `source`、`video`、`audio` 不生成媒体控件，后代回退文字仍可能进入渲染。
- `table`、`tr`、`td`、`th`、`details`、`summary`、表单、SVG、Canvas 等无专用布局；未知标签通常只保留文字 / 后代，不生成浏览器表格、折叠面板或输入框。
- `class`、`id`、`title`、`align`、事件属性等不提供通用样式或脚本能力。能识别标签 / 属性大小写，不代表支持完整 DOM。

## 6. 后端预览实现顺序

1. 选择普通通知 / PC 可选更新 / PC 强制更新，分别使用 340/310/320 或 460/440/360 的宽高参数。
2. 独立渲染标题、固定提示、操作区；标题用文字节点设置，仅正文进入 HTML 归一化器。
3. 归一化标签、空白和文字样式，清除浏览器默认标题 / 段落 / 列表 margin，移除不支持的结构和 CSS。
4. 合并文字段落内联流；列表转换为标记列 + 正文列，编号由归一化器生成，避免浏览器 `type` / `reversed` 改变结果。
5. 按本文公式计算字号、字重、图片尺寸上界后输出 CSS，不只依赖浏览器原生 CSS 运算。
6. 按目标后端基准解析链接、图片并处理占位；预览链接可只展示地址，避免点击离开管理页。
7. 提供明暗切换；强制更新固定浅色。浏览器窗口变宽时，不将固定正文宽度拉成整个 iframe 宽度。

两套管理台通过 `FireflyRichText.mountEditors()` 加载预览组件，由 `rich-text.js` 解析内容，`rich-text.css` 设置预览样式。本文记录桌面客户端的参考尺寸和渲染规则。修改预览时，请同时检查两套后端的组件。

### 6.1 布局 CSS 起点

以下 CSS 面向已归一化的结构：`.content-column` 包含标题、`.rich-viewport`、`.actions`；滚动区内为 `.rich-flow`；列表由 `.rich-list`、`.rich-item`、`.rich-marker`、正文 `.rich-flow` 构成。它不代替前述解析和换算。

```css
.client-preview {
  --client-font-size: 14px;
  --content-width: 340px; --rich-width: 310px;
  --rich-max-height: 320px; --section-gap: 8px;
  --surface: #fff; --text: #1c1f23; --rule: #d1d5db;
  --mark-bg: #fff0a3; --mark-fg: #5c4400;
  font-family: "Noto Sans SC", sans-serif;
  font-size: var(--client-font-size);
  line-height: normal; color: var(--text);
}
.client-preview[data-theme="dark"] {
  --surface: #43444a; --text: #f9f9f9; --rule: #59616d;
  --mark-bg: #665214; --mark-fg: #fff2b3;
}
.client-preview[data-mode="forced"] {
  --content-width: 460px; --rich-width: 440px;
  --rich-max-height: 360px; --section-gap: 12px;
  /* 强制更新覆盖外层 dark 设置，正文固定浅色。 */
  --surface: #fff; --text: #1c1f23; --rule: #d1d5db;
  --mark-bg: #fff0a3; --mark-fg: #5c4400;
}
.client-preview .content-column {
  width: var(--content-width);
  display: flex; flex-direction: column; gap: var(--section-gap);
}
.client-preview .popup-title { font-weight: 600; }
.client-preview[data-mode="forced"] .popup-title { font-size: 20px; font-weight: 700; }
.client-preview .rich-viewport {
  max-height: var(--rich-max-height); overflow-x: hidden; overflow-y: auto;
}
.client-preview .rich-flow { display: flex; flex-direction: column; gap: 4px; min-width: 0; }
.client-preview .rich-viewport > .rich-flow { width: var(--rich-width); margin-inline: auto; }
.client-preview .flow-block { margin: 0; overflow-wrap: anywhere; }
.client-preview .rich-list { display: flex; flex-direction: column; gap: 3px; }
.client-preview .rich-item { display: grid; grid-template-columns: auto minmax(0, 1fr); }
.client-preview .rich-marker { min-width: 20px; margin-right: 6px; text-align: right; }
.client-preview .rich-rule {
  height: 1px; border: 0; margin: 3px 0; background: var(--rule); flex: none;
}
.client-preview mark { color: var(--mark-fg); background: var(--mark-bg); }
.client-preview .rich-link { color: #1e90ff; text-decoration: underline; }
.client-preview .rich-code { font-family: Consolas, monospace; background: rgba(100,116,139,.12549); }
.client-preview .rich-pre { white-space: pre-wrap; }
.client-preview .rich-image {
  display: block; width: auto; height: auto;
  max-width: min(300px, 100%); max-height: 220px; object-fit: contain;
  /* 有尺寸声明时，将计算后的上界写为 max-width / max-height。 */
}
.client-preview .image-placeholder { font-style: italic; overflow-wrap: anywhere; }
.client-preview .actions { display: flex; justify-content: flex-end; gap: 8px; }
```

该 CSS 未实现外壳。还原普通通知外壳时，在内容列左侧加 20px 信息图标及 12px 间距，按 2.3 的 padding / border 占位构造 406px 可见卡片。强制更新在 460px 内容列外加 24px padding 和 1px 边框，构造约 510px 白色卡片。

## 7. 核心更新检查界面与顶部提示

“有核心可更新(可选)”按钮、悬停提示及 Xray / Sing-Box 等核心检查列表均为**普通文字界面**，不解释 HTML；与 `pcAppUpdate.changelog` 的应用更新富文本提示是不同入口。

| 界面 | 当前样式 |
| --- | --- |
| 顶部按钮 | 使用“退出”与右侧“三竖点”之间的可用宽度；显示完整后停止增长，不足时单行省略号；左右 margin 各 8 |
| 按钮文字 | `有核心可更新(可选)：{更新详情}` |
| 悬停提示 | 最大宽 **640**，两个文字块间距 **8**，均允许换行 |
| 悬停第一段 | “更新核心可能会使得部分节点无法正常使用。所以非必要情况下不建议更新核心！” |
| 悬停第二段 | 完整按钮文字及更新详情 |
| 核心检查对话框 | `DialogHost.Show(CheckUpdateView)`；根 margin 8、内部卡片 margin 4，继承 Semi 主题 |
| 检查列表单行 | Panel 宽 **500**，三列比例 **1:1:3**，状态文字 `WrapWithOverflow` |
| 底部操作 | 居中横排，按钮宽 **220 / 100 / 100**，每个 margin 4，内部 StackPanel margin 4 |

`CheckUpdateView` 的 `d:DesignWidth=800`、`d:DesignHeight=600` 仅供设计器使用，不是运行时固定尺寸。应用更新检查发现新版本后，使用第 2 节的可选 / 强制更新提示。

## 8. 示例、验证和维护入口

可复制 [notice-showcase.html](../Firefly/Firefly.Desktop.Tests/Fixtures/notice-showcase.html) 到后台通知或更新说明，相对链接应替换为实际页面。样例覆盖列表、分隔线、紧凑 CSS、字号上限、高亮和图片替代文字。

当前桌面富文本回归用例共 39 项，包含主题、字号、计数、地址限制、图片解码 / 比例和窄列表中的图片边界：

```powershell
# 仓库根目录执行；设置输出目录后会额外保存明暗主题渲染图。
$env:FIREFLY_RICH_TEXT_PREVIEW_DIRECTORY = "$PWD/artifacts/rich-text-preview"
dotnet test Firefly/Firefly.Desktop.Tests/Firefly.Desktop.Tests.csproj
```

输出 `rich-text-light.png`、`rich-text-dark.png` 展示 **310 宽正文**及测试容器，不含真实通知卡片外壳，不能把整张测试图宽度当作弹窗宽度。

| 源码 | 校对内容 |
| --- | --- |
| [FireflyRichText.cs](../Firefly/Firefly.Desktop/Common/FireflyRichText.cs) | 标签、CSS、间距、图片、URI、主题色 |
| [MainWindow.axaml.cs](../Firefly/Firefly.Desktop/Views/MainWindow.axaml.cs) | 通知 / 更新容器、正文调用宽度、关闭行为 |
| [MainWindow.axaml](../Firefly/Firefly.Desktop/Views/MainWindow.axaml) | 顶部更新按钮和悬停布局 |
| [CheckUpdateView.axaml](../Firefly/Firefly.Desktop/Views/CheckUpdateView.axaml) | 核心检查列表和按钮 |
| [ThemeSettingViewModel.cs](../Firefly/Firefly.Desktop/ViewModels/ThemeSettingViewModel.cs)、[AppBuilderExtension.cs](../Firefly/Firefly.Desktop/Common/AppBuilderExtension.cs) | 主题、用户字号、默认字体 |
| [GlobalStyles.axaml](../Firefly/Firefly.Desktop/Assets/GlobalStyles.axaml)、[App.axaml](../Firefly/Firefly.Desktop/App.axaml) | 滚动规则、DialogHost 资源 |
| [Directory.Packages.props](../Firefly/Directory.Packages.props) | Avalonia 12.1.1 / Semi.Avalonia 12.1.0.1 锁定版本 |
| [Node.js schema.ts](nodejs/src/modules/runtime-config/schema.ts)、[Worker schema.ts](worker/src/modules/runtime-config/schema.ts) | 字段和长度上限 |
| [Node.js rich-text.js](nodejs/public/console/rich-text.js)、[Worker rich-text.js](worker/public/console/rich-text.js) | 当前网页预览组件 |

渲染器、主题包、弹窗容器变化时应同步本规范。主题外壳测量值适用于当前依赖和默认布局；字体 / 字号、系统缩放、动画中间帧、后续主题升级都可能影响测量，应优先以正文硬参数和实际客户端对照为准。
