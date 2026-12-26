import { defineConfig } from 'vitepress'
import { copyFile } from 'node:fs/promises'
import { join } from 'node:path'

export default defineConfig({
  lang: 'zh-CN',
  title: 'QuickDict',
  description: 'Windows 离线查词与翻译使用指南',
  base: '/docs/',
  outDir: '../docs/docs',
  async buildEnd({ outDir }) {
    await copyFile(new URL('./release.js', import.meta.url), join(outDir, 'release.js'))
  },
  srcExclude: ['README.md'],
  head: [
    ['link', {rel: 'icon', href: '/docs/quickdict.svg', type:'image/svg+xml'}],
    ['link', {
      rel:'stylesheet', href:'https://cdn.jsdelivr.net/npm/misans@5.0.0/lib/Normal/MiSansVF.min.css',
      crossorigin:'anonymous', referrerpolicy:'no-referrer',
      integrity:'sha384-U8x6g07nETBORc1rxhodvJEdXMoxjXAX1LL5KfS6tBNDfHMlYJPjGR/GX+8x6Zv+',
      media:'print', onload:"this.media='all'"
    }]
  ],
  themeConfig: {
    logo: '/quickdict.svg',
    nav: [
      {text: '使用指南', link: '/guide/start', activeMatch: '/guide/'},
      {text: '常见问题', link: '/faq'},
      {text: '返回官网', link: 'https://quickdict.potatohub.top/', target: '_self'}
    ],
    sidebar: [
      { text: '开始使用', items: [
        {text: '下载与安装', link:'/guide/start'},
        {text: '第一次查词', link:'/guide/lookup'}]},
      { text:'翻译指南', items:[
        {text:'离线翻译',link:'/guide/offline'},
        {text:'离线翻译引擎',link:'/guide/engines'},
        {text:'在线翻译',link:'/guide/ai'},
        {text:'截图识别',link:'/guide/ocr'}]},
      { text:'功能指南', items:[
        {text:'英文朗读',link:'/guide/voice'},
        {text:'悬浮窗与快捷键',link:'/guide/window'}]},
      { text:'维护与帮助', items:[
        {text:'组件管理与更新',link:'/guide/update'},
        {text:'常见问题',link:'/faq'},
        {text:'数据与隐私',link:'/privacy'}]}
    ],
    outline: {label:'本页目录',level:[2,3]},
    docFooter:{prev:'上一篇',next:'下一篇'},
    returnToTopLabel:'返回顶部', sidebarMenuLabel:'目录',
    darkModeSwitchLabel:'切换主题',lightModeSwitchTitle:'浅色模式',darkModeSwitchTitle:'深色模式',
    socialLinks:[{icon:'github',link:'https://github.com/miyabizzz/QuickDict'}],
    search:{provider:'local',options:{
      // Only the search index receives extra word boundaries for Chinese.
      _render(source, env, md) {
        const html = md.render(source, env)
        if (env.frontmatter?.search === false || env.frontmatter?.layout === 'home') return ''
        const words = new Intl.Segmenter('zh-CN', { granularity: 'word' })
        return html.replace(/<p>([\s\S]*?)<\/p>/g, (p, body) => {
          const terms = Array.from(words.segment(body.replace(/<[^>]*>/g,' ')))
            .filter(x => x.isWordLike && /[\u4e00-\u9fff]/.test(x.segment))
            .map(x => x.segment)
          const glossary = ['截图','截图识别','框选','预加载','引擎','释放','在线翻译','离线翻译引擎','划词','查词','离线','组件','快捷键','悬浮窗','纠错','反查','语音包','运行时','密钥','提示词','便携版','安装','离线翻译']
          return p + '<p> ' + [...new Set([...terms, ...glossary.filter(x => body.includes(x))])].join(' ') + ' </p>'
        })
      },
      translations:{
      button:{buttonText:'搜索文档',buttonAriaLabel:'搜索文档'},
      modal:{noResultsText:'没有找到相关内容',resetButtonTitle:'清空',displayDetails:'显示详情',
        footer:{selectText:'选择',navigateText:'切换',closeText:'关闭'}}
    }}},
  }
})
