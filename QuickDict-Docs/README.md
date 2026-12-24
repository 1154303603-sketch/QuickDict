# QuickDict 文档维护

使用 Node.js 22 或更新的兼容版本，在 QuickDict-Docs 中运行 npm ci 和 npm run dev，访问终端显示的 /docs/ 地址。

在 website 的开发分支中修改 Markdown，运行 npm run build 生成 ../docs/docs/。将源码和生成目录一起提交 PR。发布源是 website 的 /docs，根目录的 index.html、CNAME 和 .nojekyll 需要保留。
