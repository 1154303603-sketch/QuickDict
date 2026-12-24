import { test } from 'node:test'
import assert from 'node:assert/strict'
import { selectRelease, latestRelease, fallback } from '../.vitepress/release.js'

function release(version, size) {
  const name = 'QuickDict-' + version + '-Windows-x64.zip'
  const url = 'https://github.com/miyabizzz/QuickDict/releases/download/v' + version + '/' + name
  return {tag_name:'v' + version, assets:[{state:'uploaded', name, size, browser_download_url:url}]}
}

test('version, size and archive follow the same release', () => {
  for (const [version, size] of [['2.0.0', 23], ['2.3.4.5', 67]]) {
    const data = release(version, size * 1048576)
    assert.deepEqual(selectRelease(data), { version, size:size + '.0 MB', url:data.assets[0].browser_download_url })
  }
})
test('never links to drafts, previews, patches or foreign attachments', () => {
  const data = release('2.0.0', 1048576)
  const asset = data.assets[0]
  for (const item of [null, {...data,draft:true}, {...data,prerelease:true}, {...data,assets:[]},
    {...data, assets:[{...asset, browser_download_url:'https://example.org/archive'}]},
    {...data, assets:[{...asset, state:'starter'}]},
    {...data, assets:[{...asset, name:asset.name.replace('Windows','Patch-Windows'),
      browser_download_url:asset.browser_download_url.replace('Windows','Patch-Windows')}]}]) {
    assert.equal(selectRelease(item).url, fallback.url)
    assert.equal(selectRelease(item).size, '')
  }
})
test('rate limit and network failures retain latest release link', async t => {
  const request = t.mock.method(globalThis, 'fetch', async () => ({ok:false,status:403}))
  assert.equal(await latestRelease(), fallback)
  request.mock.mockImplementation(async () => {throw Error('offline')})
  assert.equal(await latestRelease(), fallback)
})
