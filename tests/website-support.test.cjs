const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const website = path.join(__dirname, '../website');
const support = path.join(website, 'support');
const html = fs.readFileSync(path.join(support, 'index.html'), 'utf8');
const home = fs.readFileSync(path.join(website, 'index.html'), 'utf8');
assert.match(home, /class="footer-support" href="\.\/support\/" data-language-link/);
assert.match(html, /rel="canonical" href="https:\/\/www\.desktoptools\.cc\/support\/"/);
for (const [, asset] of html.matchAll(/(?:href|src)="(\.\.?\/[^"]+)"/g)) {
  assert.ok(fs.existsSync(path.resolve(support, asset.split(/[?#]/)[0])), `Missing support asset ${asset}`);
}
const site = fs.readFileSync(path.join(website, 'site.js'), 'utf8');
const translations = vm.runInNewContext(`(${site.match(/const translations = (\{[\s\S]*?\n\});/)[1]})`);
for (const [, key] of html.matchAll(/data-i18n(?:-aria)?="([^"]+)"/g)) {
  for (const [language, dictionary] of Object.entries(translations)) {
    assert.ok(dictionary[key], `Missing support translation ${key} for ${language}`);
  }
}

for (const key of ['helpStar','helpCode','helpIssues','helpTranslate','helpShare'])
  assert.match(html, new RegExp('data-i18n="' + key + '"'));
for (const route of ['/issues','/blob/main/CONTRIBUTING.md','/blob/main/docs/localization.md'])
  assert.ok(html.includes('https://github.com/vg2222/DesktopTools' + route));
assert.doesNotMatch(html + home + site, /wallet|usdt|tronscan|donation/i);
assert.doesNotMatch(site, /addEventListener\(["']wheel|window\.scrollTo\(/);
console.log('Community support and native scrolling checks passed.');
