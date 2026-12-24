# AI 翻译

AI 翻译默认关闭。只需要本地翻译时，可以跳过本页。

## 申请 API Key

在下表中选择你准备使用的服务商，登录官方控制台，创建一个供 QuickDict 使用的 API Key（接口密钥）。只需选择一家。

| 服务商 | 官方申请入口 |
| --- | --- |
| DeepSeek | [DeepSeek 开放平台 · API keys](https://platform.deepseek.com/api_keys) |
| 通义千问 | [阿里云百炼 · 北京地域 API Key](https://bailian.console.aliyun.com/cn-beijing/model/settings/api-key) |
| 智谱 GLM | [智谱开放平台 · API 密钥](https://open.bigmodel.cn/usercenter/proj-mgmt/apikeys) |
| OpenAI | [OpenAI Platform · API keys](https://platform.openai.com/api-keys) |

复制新密钥并粘贴到 QuickDict 的「AI 设置」中。不要把控制台的网址填进接口地址栏。使用百炼时，密钥和接口地址需要属于同一地域，详见[各地域的配置说明](https://help.aliyun.com/zh/model-studio/get-api-key)。

::: tip 保护密钥
只在自己的设备上填写密钥。若不慎公开，请立即到对应控制台撤销并重新创建。使用前请查看服务商的计费规则。
:::

## 连接服务

1. 在「设置 → 查词、翻译与朗读 → 翻译 → AI 翻译」打开「启用 AI 翻译」。
2. 点击「AI 设置」，选择 DeepSeek、通义千问、智谱、OpenAI 或自定义兼容接口。
3. 填入服务商提供的模型名称和 API 密钥。选择自定义接口时，核对服务地址和模型名称是否属于同一服务。
4. 用一句不含隐私的短句测试，例如 `The train is on time.`，提交后选「AI」。

::: warning 数据与费用
请求会把原文和提示词发送给所选服务商，可能产生费用。请勿把密钥贴到问题反馈或截图里。
:::

## 对照译文

本地和 AI 都可用时，已有译文后按回车可来回切换，也可以轻点「本地」或「AI」。最近的结果会在本次运行期间缓存。点击圆形箭头可重新请求。

## 调整提示词

在「提示词」中说明语气或术语偏好，例如「保留产品名称，使用简洁的技术说明风格」。出现格式错误时，先恢复默认提示词。自定义接口需要按要求返回只有 translation 字段的 JSON 对象。

请求失败时先核对密钥权限、模型名称、服务地址和余额。保留错误信息，反馈前遮住密钥和原文。
