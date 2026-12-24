const repo = 'miyabizzz/QuickDict'
const releases = 'https://github.com/' + repo + '/releases'
export const fallback = { url: releases + '/latest', version: '', size: '' }

export function selectRelease(data) {
  if (!data || data.draft || data.prerelease || typeof data.tag_name !== 'string') return fallback
  const version = data.tag_name.replace(/^v/i, '')
  if (!/^\d+(?:\.\d+){1,3}(?:[-.][\w.-]+)?$/.test(version)) return fallback
  const result = { ...fallback, version }
  const assets = Array.isArray(data.assets) ? data.assets : []
  const prefix = releases + '/download/' + data.tag_name + '/'
  const zip = assets.find(a => a?.state === 'uploaded' &&
    /^QuickDict(?:[-_][\w.-]+)?[-_]Windows[-_]x64\.zip$/i.test(a.name) &&
    !/(?:offline|delta|patch|update|symbols|debug|full|source)/i.test(a.name) &&
    a.browser_download_url === prefix + a.name &&
    Number.isSafeInteger(a.size) && a.size > 0)
  if (zip) {
    result.url = zip.browser_download_url
    result.size = (zip.size / 1048576).toFixed(1) + ' MB'
  }
  return result
}

export async function latestRelease() {
  const controller = new AbortController()
  const timer = setTimeout(() => controller.abort(), 6000)
  try {
    const res = await fetch('https://api.github.com/repos/' + repo + '/releases/latest', {
      signal: controller.signal, credentials: 'omit', referrerPolicy: 'no-referrer'
    })
    return res.ok ? selectRelease(await res.json()) : fallback
  } catch {
    return fallback
  } finally {
    clearTimeout(timer)
  }
}
