const fs = require('node:fs');
const path = require('node:path');
const { execFileSync } = require('node:child_process');

const tag = 'v2.1.1';
const languages = 'en ru de fr es uk zh pt ja pl tr it'.split(' ');
const repo = 'vg2222/DesktopTools';
const directory = path.resolve(__dirname, '../news');
const template = require('../news/release-2.1.1.json');

// Keep the public feed readable by installed 1.x clients. Never give it a
// placeholder date or write a preview announcement into the bundled feed.
function prepare(feed, release) {
  if (release.tag_name !== tag || release.draft !== false || release.prerelease !== false ||
      !release.published_at || !(Date.parse(release.published_at) <= Date.now()) ||
      release.html_url !== template.url) throw new Error('Expected the published stable DesktopTools 2.1.1 release.');
  for (const name of ['DesktopTools-2.1.1-win-x64-setup.exe', 'DesktopTools-2.1.1-win-x64-portable.zip', 'SHA256SUMS.txt', 'release.json']) {
    if (!release.assets.some(a => a.name === name && a.state === 'uploaded' && a.size > 0))
      throw new Error('Missing published asset: ' + name);
  }
  if (feed.schemaVersion !== 1 || !Array.isArray(feed.items)) throw new Error('Unknown News feed format');
  if (feed.items.some(i => i.id === template.id)) return null;
  for (const [field, limit] of [['title', 100], ['message', 500]]) {
    for (const language of languages) {
      const text = template[field][language];
      // The leading LF separates the message from the title on 1.x clients.
      const body = field === 'message' && text?.startsWith('\n') ? text.slice(1) : text;
      if (!body?.trim() || text.length > limit || /[\x00-\x1f]/.test(body))
        throw new Error('Invalid release News translation: ' + language + ' ' + field);
    }
  }
  const item = { ...template, publishedUtc: release.published_at };
  const updated = { ...feed, items: [item, ...feed.items] };
  const output = JSON.stringify(updated, null, 2) + '\n';
  if (updated.items.length > 20 || Buffer.byteLength(output) > 65536)
    throw new Error('Review older announcements before adding a new item.');
  return output;
}

if (require.main === module) {
  const release = JSON.parse(execFileSync('gh', ['api', 'repos/' + repo + '/releases/latest'], { encoding: 'utf8' }));
  const file = path.join(directory, 'announcements.json');
  const output = prepare(JSON.parse(fs.readFileSync(file, 'utf8')), release);
  if (output) fs.writeFileSync(file, output);
}
module.exports = { prepare };
