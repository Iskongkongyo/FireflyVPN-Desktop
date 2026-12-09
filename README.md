# 流萤加速器（FireflyVPN）

流萤加速器是一个基于 [v2rayN](https://github.com/2dust/v2rayN) 深度定制的桌面网络代理客户端，提供简洁的节点管理、订阅更新、系统代理、分流规则与 TUN 模式等功能。

[![GitHub](https://img.shields.io/badge/GitHub-FireflyVPN--Desktop-181717?logo=github)](https://github.com/Iskongkongyo/FireflyVPN-Desktop)
[![Telegram](https://img.shields.io/badge/Telegram-频道-26A5E4?logo=telegram&logoColor=white)](https://t.me/+N3h80bmqvVMwYzll)
[![License](https://img.shields.io/badge/License-GPL--3.0-blue.svg)](LICENSE)

## 功能特点

- 支持 sing-box、Xray、Mihomo 等代理核心
- 支持订阅管理、节点导入、节点分组与测速
- 支持系统代理、PAC、路由分流和 TUN 模式
- 支持 Windows、Linux 与 macOS 桌面环境
- 提供首次使用的新手引导，以及 Windows 安装包与卸载清理选项

## 下载与使用

请前往项目的 [Releases 页面](https://github.com/Iskongkongyo/FireflyVPN-Desktop/releases) 下载适合系统架构的最新版本。

首次启动后，导入订阅或节点链接，选择节点并开启系统代理或 TUN 模式即可使用。更多操作说明可参考上游 [v2rayN Wiki](https://github.com/2dust/v2rayN/wiki)。

> [!TIP]
> 使用代理服务前，请确认当地法律法规、网络服务条款及所在组织的网络管理要求。

## 开发与打包

后端部署参见 [Node.js](./backend/nodejs/DEPLOY_NODE.md) 或 [Cloudflare Worker](./backend/worker/README.md)。客户端打包参见 [Windows 打包说明](./installer/README.md)。

## 社区

- Telegram 频道：[https://t.me/+N3h80bmqvVMwYzll](https://t.me/+N3h80bmqvVMwYzll)
- 项目地址：[https://github.com/Iskongkongyo/FireflyVPN-Desktop](https://github.com/Iskongkongyo/FireflyVPN-Desktop)

## 开源与致谢

本项目基于 [v2rayN](https://github.com/2dust/v2rayN) 开发，感谢 v2rayN 及所有上游开源项目的贡献者。

本项目采用 [GNU General Public License v3.0](LICENSE)（GPL-3.0）开源。发布、修改或再分发时，请遵守许可证要求，并保留上游版权与许可声明。
