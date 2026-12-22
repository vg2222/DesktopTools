const test = require('node:test');
const assert = require('node:assert/strict');
const { prepare } = require('../scripts/prepare-release-news.cjs');
const feed = require('../news/announcements.json');
const release = {
  tag_name: 'v2.1.0', draft: false, prerelease: false,
  published_at: '2026-01-02T03:04:05Z',
  html_url: 'https://github.com/vg2222/DesktopTools/releases/tag/v2.1.0',
  assets: ['DesktopTools-2.1.0-win-x64-setup.exe', 'DesktopTools-2.1.0-win-x64-portable.zip', 'SHA256SUMS.txt']
    .map(name => ({ name, state: 'uploaded', size: 1024 }))
};
const fixture = { ...feed, items: feed.items.filter(i => i.id !== 'desktoptools-2-1-0') };

test('only a published, complete stable release can prepare the announcement', () => {
  for (const change of [{ draft: true }, { prerelease: true }, { tag_name: 'v2.1.0-beta' },
    { published_at: null }, { published_at: '2999-01-01T00:00:00Z' }, { assets: release.assets.slice(1) },
    { html_url: 'https://example.com/' }])
    assert.throws(() => prepare(fixture, { ...release, ...change }));
});
test('all translations use one publication date and ID, and existing items survive', () => {
  const updated = JSON.parse(prepare(fixture, release));
  const [item, ...previous] = updated.items;
  assert.equal(item.id, 'desktoptools-2-1-0');
  assert.equal(item.publishedUtc, release.published_at);
  assert.equal(item.kind, 'news');
  assert.equal(Object.keys(item.title).length, 12);
  assert.equal(Object.keys(item.message).length, 12);
  for (const language of Object.keys(item.title)) {
    assert.match(item.message[language], /^\n\S[^\r\n]*$/);
    assert.doesNotMatch(item.title[language], /[\r\n]/);
  }
  assert.deepEqual(previous, fixture.items);
  assert.equal(prepare(updated, release), null);
});
test('full feeds require review instead of dropping older items', () => {
  assert.throws(() => prepare({ schemaVersion: 1, items: Array(20).fill(fixture.items[0]) }, release));
});
