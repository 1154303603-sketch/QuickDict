import DefaultTheme from 'vitepress/theme-without-fonts'
import './style.css'
import Layout from './Layout.vue'
import Download from './Download.vue'

export default {
  extends: DefaultTheme,
  Layout,
  enhanceApp({ app }) {
    app.component('ReleaseDownload', Download)
  }
}
