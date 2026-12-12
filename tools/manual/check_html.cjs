// Isolated headless browser: no user browser profile or visible window.
const fs = require('node:fs');
const path = require('node:path');
const { pathToFileURL } = require('node:url');
const { chromium } = require(process.argv[2] || 'playwright');
const base = path.resolve('artifacts/user-manual/0.79.14-release');
const guide = path.join(base, 'ModalTesting-0.79.14-操作手册与练习', '开始阅读.html');
(async () => {
  const browser = await chromium.launch({ channel: 'chrome', headless: true });
  try {
    const page = await browser.newPage({ viewport: { width: 1600, height: 1000 }, deviceScaleFactor: 1 });
    const errors = []; page.on('pageerror', e => errors.push(String(e)));
    await page.goto(pathToFileURL(guide).href);
    const count = await page.locator('section[id^=p]').count();
    const expected = JSON.parse(fs.readFileSync(path.join(base, 'page-manifest.json'), 'utf8')).length;
    if (count !== expected) throw new Error('Incomplete HTML guide: ' + count);
    await page.locator('nav a[href="#p18"]').click();
    await page.locator('#p18 .image-button').click();
    if (!await page.locator('#viewer').evaluate(e => e.open)) throw new Error('Screenshot viewer did not open');
    await page.locator('#actual').click();
    if (!await page.locator('.zoom-body').evaluate(e => e.classList.contains('original'))) throw new Error('Original size unavailable');
    await page.keyboard.press('Escape');
    if (await page.locator('#viewer').evaluate(e => e.open)) throw new Error('Escape did not close viewer');
    await page.screenshot({ path: path.join(base, 'html-desktop.png') });
    await page.setViewportSize({ width: 800, height: 900 });
    await page.goto(pathToFileURL(guide).href + '#p5');
    await page.locator('#p5').scrollIntoViewIfNeeded();
    await page.screenshot({ path: path.join(base, 'html-compact.png') });
    if (await page.evaluate(() => document.documentElement.scrollWidth > innerWidth + 1)) throw new Error('Compact HTML horizontally overflows');
    if (errors.length) throw new Error(errors.join('\n'));
    fs.writeFileSync(path.join(base, 'html-check.json'), JSON.stringify({ status: 'passed', pages: count, errors, imageViewer: true, escape: true, compactNoOverflow: true }, null, 2));
    console.log(`HTML: ${count} pages, viewer, zoom, Escape and compact layout passed.`);
  } finally { await browser.close(); }
})().catch(e => { console.error(e); process.exitCode = 1; });
