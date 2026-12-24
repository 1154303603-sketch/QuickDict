<script setup>
import { inject } from 'vue'
import { fallback } from '../release.js'
const release = inject('quickdict-release')
</script>
<template>
  <p>
    <template v-if="release.size">
      <a :href="release.url">下载 {{ release.version }} 便携 ZIP（{{ release.size }}）</a> ·
    </template>
    <a :href="fallback.url">{{ release.size ? '查看发布说明' : '前往 GitHub 下载最新正式版' }}</a>
  </p>
</template>
