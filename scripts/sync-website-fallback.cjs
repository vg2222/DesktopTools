// Keep static text available to browsers without JavaScript and to search engines.
const fs = require('node:fs');
const path = require('node:path');
const site = path.resolve(__dirname, '../website');
const script = fs.readFileSync(path.join(site, 'site.js'), 'utf8');
const { en } = JSON.parse(script.match(/const translations = (\{[\s\S]*?\n\});/)[1]);
for (const page of ['index.html', 'support/index.html']) {
  const file = path.join(site, page);
  const html = fs.readFileSync(file, 'utf8');
  const synced = html.replace(/(data-i18n="(\w+)"[^>]*>)[^<]*(?=<\/)/g, (_, tag, key) => {
    if (!Object.hasOwn(en, key)) throw new Error(`Missing English text for ${key}`);
    return tag + en[key].replaceAll('&', '&amp;').replaceAll('<', '&lt;');
  });
  if (synced !== html) fs.writeFileSync(file, synced);
}
