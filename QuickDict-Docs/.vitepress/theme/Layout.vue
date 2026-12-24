<script setup>
import DefaultTheme from 'vitepress/theme-without-fonts'
import { useData, withBase } from 'vitepress'
import { onMounted, provide, shallowRef, watch } from 'vue'
import { fallback, latestRelease } from '../release.js'

const { frontmatter } = useData()
const release = shallowRef(fallback)
provide('quickdict-release', release)
onMounted(() => {
  let pending
  watch(() => frontmatter.value.layout === 'home' || frontmatter.value.download === true, async needed => {
    if (!needed) return
    pending ??= latestRelease()
    release.value = await pending
  }, { immediate: true })
})
</script>

<template>
  <DefaultTheme.Layout>
    <template #home-hero-actions-after>
      <div class="hero-links">
        <a :href="withBase('/guide/start.html')">快速上手</a>
        <a :href="release.url">{{ release.size ? '下载 Windows 版' : '查看最新发布 ↗' }}</a>
      </div>
    </template>
    <template #layout-bottom>
      <footer v-if="frontmatter.layout === 'home'">
        QuickDict {{ release.version }} · Windows 10 / 11 x64 · <a href="https://hyperos.mi.com/font/">MiSans 字体</a>
      </footer>
    </template>
  </DefaultTheme.Layout>
</template>

<style scoped>
.hero-links { display:flex; flex-wrap:wrap; gap:12px; margin-top:32px }
.hero-links a { border-radius:24px; padding:9px 20px; font-size:14px; font-weight:600;
  color:var(--vp-button-alt-text); background:var(--vp-button-alt-bg) }
.hero-links a:first-child { color:var(--vp-button-brand-text); background:var(--vp-button-brand-bg) }
.hero-links a:hover { filter:brightness(.94) }
footer { text-align:center; padding:30px; border-top:1px solid var(--vp-c-divider);
  font-size:14px; color:var(--vp-c-text-2) }
@media(max-width:959px) { .hero-links { justify-content:center } }
</style>
