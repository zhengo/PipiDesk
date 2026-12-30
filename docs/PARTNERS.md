# PipiDesk · 连接自己的智能体

Windows 0.15.0 的聊天连接为可选试验功能。已用虚构数据测试窗口和协议，新增渠道的真实账号、订阅扣减、模型可用性和账单仍待联调。仅支持文字。安装后可先离线使用玩偶与提醒。

## 发送前，先确认谁付费

离线玩偶、作息和本地报告不消耗模型额度。只需授权一次，指的是下次可复用连接。**是否收费、从谁的账户扣费，由实际调用的服务决定。** PipiDesk 当前无法读取各平台的实时余额，也无法保证免费额度用完后自动停止。

| 连接方式 | 从哪里扣 | 发送前要核对什么 |
| --- | --- | --- |
| 原来的 Dot · Slack | 通过 Slack 联系原 Dot，无需向 PipiDesk 提供 OpenAI API Key。Dot 的使用按对应 ChatGPT 账号或工作区规则处理。 | 先核对收件人和套餐。委派给 Codex 或 ChatGPT Work 的任务可能消耗相应额度或另计费用。[Dot 使用说明](https://help.openai.com/en/articles/20001530-getting-started-with-your-dot) |
| 扣子 · OAuth 应用 | 调用内置模型等平台资源时，按 OAuth 应用创建者对应的个人或企业账户结算。若智能体使用火山方舟模型，模型费由方舟接入点创建者承担。 | 核对谁创建了应用和模型接入点。用自己的账号登录并不能确定由自己付费。[扣子计费主体](https://docs.coze.cn/coze_pro_payer) |
| 阿里百炼 · 应用 ID 和通用 API Key | 按阿里云账户的模型调用量结算。符合条件的免费额度可抵扣部分用量，用完或到期后可能继续按量收费。 | 核对模型和业务空间，在支持的模型上开启「免费额度用完即停」。第三方工具仍可能另外收费。[应用费用](https://help.aliyun.com/zh/model-studio/single-agent-application) · [免费额度规则](https://help.aliyun.com/zh/model-studio/new-free-quota/) |

首条测试消息也可能产生费用。若未收到完整回复，请先核对平台调用记录再决定是否重发。使用团队或他人的应用时，先征得付费方同意。

### 优先使用已有订阅

这些入口提供个人交互式文本问答。请在对应平台确认自己的套餐包含所需权益、支持该用途并已开通对应模型。仅有 App 登录状态不够。第三方客户端可用性、风控、地区和模型清单以平台实际返回为准。

| 入口 | 如何配置 | 哪些额度会减少 |
| --- | --- | --- |
| Kimi Code | 选择模型，填写国内 Kimi Code 专用 Key，仅供本人交互式编程问答 | 使用适用的会员额度及加油包，受频率和套餐限制。参阅[会员指南](https://www.kimi.com/help/kimi-code/membership-guide)和[使用规范](https://www.kimi.com/help/kimi-code/community-guidelines) |
| MiniMax M Plan | 填国内 M Plan 订阅 Key | 先消耗套餐，用尽后可能继续扣积分包。可在平台关闭自动扣积分。参阅[套餐规则](https://platform.minimax.cn/docs/m-plan/faq)和[工具接入](https://platform.minimax.cn/docs/m-plan/other-tools) |

**WorkBuddy 暂未接入。** 智能体中心仅显示状态。官方[本地助理 API](https://open.workbuddy.cn/docs/openapi)要求应用获得对应权限和用户授权。[第三方应用说明](https://open.workbuddy.cn/docs/third-party-app)列出的对话能力面向获批的硬件接入应用。PipiDesk 尚未获得该权限，个人会员能否抵扣也未确认。请勿填写 WorkBuddy 密码或令牌。

没有接入 Kimi Claw 或 MaxClaw 的既有会话。以上入口不继承原应用的工具、记忆或历史。不要使用网页登录凭据、Cookie 或他人的订阅。

### 按量计费的模型

- [DeepSeek](https://api-docs.deepseek.com/zh-cn/quick_start/pricing/) 使用开放平台 API Key。豆包模型使用火山方舟北京地域的 Key，需在[火山方舟](https://www.volcengine.com/product/ark)开通所选模型。按各自平台的模型及用量结算。
- [百炼模型](https://help.aliyun.com/zh/model-studio/compatibility-of-openai-with-dashscope) 通过北京地域百炼通用 Key 使用千问、GLM、Kimi、MiniMax 或 DeepSeek。费用记在阿里云账户上。与上一节同名的模型也要另算，个人 App 会员不能抵扣此处用量。
- 在智能体中心点对应平台的加号，选模型、填名称和对应 Key 后保存。每条连接单独保存。程序只连接内置的官方地址。保存时只检查输入格式，第一次主动发送才会联网验证。

### 首次发送和本机上限

原伙伴继续沿用 Slack 设置。其他连接首次发送前显示计费说明，取消时保留草稿且不请求平台。确认仅对本连接生效。更新凭据后再次确认。订阅不通时不会改走付费路线。

可为每条新接入的连接设置 0 到 9999 的月发送上限，0 表示不限。按本机日历月计数，达到上限停止，失败也计一次。管理页可单独改上限，无需重填凭据。移除后重新添加会重置计数。此计数不含其他客户端，无法反映实际扣款、剩余额度或一次请求内的工具费用。请在服务商控制台另设预算或停用超额扣费。

## 选伙伴

右键玩偶 → 智能体中心，或点聊天窗中的伙伴名称。默认保留原有的 [Slack 伙伴](../windows/slack-pilot/README.md)，可另加最多 12 个智能体。保存后点「使用」才切换。发送前看清名称与平台。等待上一条收发结束后再切换。失败不会改投其他伙伴或自动重发。

## 扣子

1. 准备已发布到 API 渠道的智能体，记下数字 Bot ID。按[扣子 PKCE 文档](https://docs.coze.cn/developer_guides_oauth_pkce)配置个人 PKCE 应用，授予 chat 权限，使用本机试验回调 `http://localhost:53682/dotdesk/callback`。确认控制台允许该回调再继续。
2. 点「＋ 扣子」，填名称、Bot ID 和以 `.app.coze` 结尾的 Client ID。在系统浏览器中核对页面、账号和权限再同意。无需在程序里填写密码或应用密钥。
3. 在授权有效期内按需续期。撤权、刷新失败或过期需重新授权。通过[对话接口](https://docs.coze.cn/developer_guides_chat_v3)读取完成事件，只显示最终文本回复。

## 阿里百炼

1. 准备北京地域已发布的经典智能体应用，核对应用 ID 和同一业务空间的专用 API Key。限制可用权限与预算。参阅[百炼应用调用说明](https://help.aliyun.com/zh/model-studio/call-single-agent-application/)。
2. 点「＋ 阿里百炼」，填写名称、应用 ID 和 API Key，点「保存连接」。保存在本机，首次主动发送时才验证。密钥失效后在「管理」里更新。

## 使用、隐私和撤销

- 各平台可能按量计费并保留对话。首次使用建议只发无敏感信息的短句，再试一次追问和重启后的续聊。异常时先在平台核对是否已产生调用。
- 每条连接有独立的本地编号。保存在 Windows 当前用户 DPAPI 加密文件中的内容包括连接配置、凭据、当前选择、会话标识、月度计数与上限、费用确认状态。模型直连会把本次运行中该连接最近两轮完整问答一并发送，可能增加输入用量。退出后这部分上下文清空。不会自动导入网页历史。草稿与最近回复只在本次运行内保留。不要共享配置目录、凭据或包含授权页面的截图。
- 在「管理」选择新会话、移除或更新连接前请先保留草稿。这些操作会清除对应伙伴的本机草稿与最近回复。清理本地数据不会删除平台历史，完整撤权需在各平台控制台执行。原伙伴授权在「常规」中单独管理。
- 产品不会把提醒、节奏报告或其他伙伴的聊天附到请求中。若气泡可能被旁人看到，可在常规设置关闭收到回复时弹出气泡。
