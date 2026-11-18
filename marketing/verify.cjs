// Local QA, not a site dependency. Needs playwright-core and a Chromium-based browser:
//   PLAYWRIGHT_CORE=<path to playwright-core>  (default: resolve 'playwright-core' normally)
//   BROWSER_PATH=<browser executable>          (default: Microsoft Edge's standard install path)
const { chromium } = require(process.env.PLAYWRIGHT_CORE || 'playwright-core');
const path = require('node:path');
const fs = require('node:fs');
const http = require('node:http');
// Serve the folder over HTTP, as a real host would. Font preloads are blocked on file:// URLs.
const types = { '.html': 'text/html', '.css': 'text/css', '.js': 'text/javascript', '.png': 'image/png', '.svg': 'image/svg+xml', '.woff2': 'font/woff2' };
const server = http.createServer((req, res) => {
  const pathname = decodeURIComponent(new URL(req.url, 'http://x').pathname);
  const file = path.join(__dirname, pathname.endsWith('/') ? pathname + 'index.html' : pathname);
  if (!file.startsWith(__dirname) || !fs.existsSync(file)) { res.writeHead(404); return res.end(); }
  res.writeHead(200, { 'content-type': types[path.extname(file)] || 'application/octet-stream' }); fs.createReadStream(file).pipe(res);
});
let url;
async function settle(page) {
  await page.locator('img').evaluateAll(images => images.forEach(img => img.loading = 'eager'));
  await page.waitForFunction(() => [...document.images].filter(img => img.id !== 'dialog-image').every(img => img.complete && img.naturalWidth));
  await page.evaluate(() => document.fonts.ready);
}
(async () => {
  await new Promise(r => server.listen(0, '127.0.0.1', r));
  url = `http://127.0.0.1:${server.address().port}/`;
  const browser = await chromium.launch({ executablePath: process.env.BROWSER_PATH || 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', headless: true });
  const page = await browser.newPage({ viewport: { width: 1440, height: 1000 }, reducedMotion: 'reduce' });
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  page.on('console', m => { if (m.type() === 'error') errors.push(m.text()); });
  await page.goto(url); await settle(page);
  const scene = () => page.locator('#screen').getAttribute('data-scene');
  await page.locator('#tab-recording').click();
  if (await scene() !== 'recording') throw Error('Recording Mode scene did not start');
  await page.screenshot({ path: path.join(__dirname, 'preview-desktop.png'), fullPage: true });
  await page.locator('#tab-keyboard').click();
  for (let i = 0; i < 5; i++) await page.keyboard.press('Escape');
  await page.waitForTimeout(400);
  if (await scene() !== 'recording') throw Error('Five Escape presses did not unlock the keyboard scene');
  await page.locator('#tab-restore').click();
  if (await scene() !== 'restored') throw Error('Demo did not restore');
  await page.locator('.sw-tile').nth(3).click();
  if (await page.locator('#sd-name').textContent() !== 'Mute Microphone') throw Error('Switch detail did not update');
  await page.locator('.feature-list [data-shot=settings]').click();
  await page.waitForFunction(() => document.getElementById('shot').src.endsWith('poise-settings.png'));
  await page.locator('#price-button').click();
  if (!await page.locator('#purchase-status').isVisible()) throw Error('Pricing notice absent');
  await page.locator('#shot-button').click();
  if (!await page.locator('#image-dialog').isVisible()) throw Error('Screenshot viewer absent');
  await page.keyboard.press('Escape');
  if (await page.locator('#image-dialog').isVisible()) throw Error('Screenshot viewer did not close');
  await page.getByText('How much will it cost?', { exact: true }).click();
  if (!await page.locator('details').filter({ hasText: 'How much will it cost?' }).evaluate(el => el.open)) throw Error('FAQ did not expand');
  for (const width of [360, 390, 768, 1024, 1440]) {
    await page.setViewportSize({ width, height: 900 });
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth > innerWidth);
    if (overflow) throw Error(`Horizontal overflow at ${width}`);
  }
  const dark = await browser.newPage({ viewport: { width: 1440, height: 1000 }, colorScheme: 'dark', reducedMotion: 'reduce' });
  await dark.goto(url); await settle(dark); await dark.locator('#tab-backdrop').click();
  await dark.screenshot({ path: path.join(__dirname, 'preview-dark.png'), fullPage: true });
  const mobile = await browser.newPage({ viewport: { width: 390, height: 844 }, reducedMotion: 'reduce' });
  mobile.on('pageerror', error => errors.push(error.message));
  await mobile.goto(url); await settle(mobile); await mobile.locator('#tab-recording').click();
  await mobile.screenshot({ path: path.join(__dirname, 'preview-mobile.png'), fullPage: true });
  // Second design: the long-form page in long-form/.
  const long = await browser.newPage({ viewport: { width: 1440, height: 1000 }, reducedMotion: 'reduce' });
  long.on('pageerror', error => errors.push('long-form: ' + error.message));
  long.on('console', m => { if (m.type() === 'error') errors.push('long-form: ' + m.text()); });
  await long.goto(url + 'long-form/'); await settle(long);
  await long.screenshot({ path: path.join(__dirname, 'preview-long-form-desktop.png'), fullPage: true });
  await long.locator('#play').click();
  if (await long.locator('#screen').getAttribute('data-scene') !== 'ready') throw Error('Long-form demo did not play');
  await long.locator('#play').click();
  if (await long.locator('#screen').getAttribute('data-scene') !== 'before') throw Error('Long-form demo did not restore');
  await long.locator('#price-button').click();
  if (!await long.locator('#purchase-status').isVisible()) throw Error('Long-form pricing notice absent');
  await long.locator('.shot').first().click();
  if (!await long.locator('#image-dialog').isVisible()) throw Error('Long-form screenshot viewer absent');
  await long.keyboard.press('Escape');
  if (await long.locator('#image-dialog').isVisible()) throw Error('Long-form screenshot viewer did not close');
  for (const width of [360, 390, 768, 1024, 1440]) {
    await long.setViewportSize({ width, height: 900 });
    if (await long.evaluate(() => document.documentElement.scrollWidth > innerWidth)) throw Error(`Long-form horizontal overflow at ${width}`);
  }
  await long.setViewportSize({ width: 390, height: 844 }); await long.goto(url + 'long-form/'); await settle(long);
  await long.screenshot({ path: path.join(__dirname, 'preview-long-form-mobile.png'), fullPage: true });
  const longBroken = await long.locator('img').evaluateAll(images => images.filter(img => img.id !== 'dialog-image' && (!img.complete || !img.naturalWidth)).map(img => img.src));
  if (longBroken.length) errors.push('long-form broken images: ' + longBroken.join(', '));
  const broken = await page.locator('img').evaluateAll(images => images.filter(img => img.id !== 'dialog-image' && (!img.complete || !img.naturalWidth)).map(img => img.src));
  if (broken.length || errors.length) throw Error(JSON.stringify({ broken, errors }));
  fs.writeFileSync(path.join(__dirname, 'VALIDATION.txt'), 'Passed in local headless Microsoft Edge, served over local HTTP: JavaScript parse; demo scenes (Recording Mode, keyboard lock unlocked with five Escape presses, restore); switch detail; feature screenshot swap; pricing notice; screenshot dialog and Escape; FAQ disclosure; no horizontal overflow at 360, 390, 768, 1024 and 1440px; images loaded; no page script errors. Light desktop, dark desktop and mobile screenshots saved. Long-form page: demo play and restore, pricing notice, screenshot dialog, no overflow at the same widths, images loaded, no script errors; desktop and mobile screenshots saved.\n');
  await browser.close(); server.close();
  console.log('Marketing page checks passed.');
})().catch(error => { console.error(error); process.exit(1); });
