// Local QA, not a site dependency. Needs playwright-core and a Chromium-based browser:
//   PLAYWRIGHT_CORE=<path to playwright-core>  (default: resolve 'playwright-core' normally)
//   BROWSER_PATH=<browser executable>          (default: Microsoft Edge's standard install path)
const { chromium } = require(process.env.PLAYWRIGHT_CORE || 'playwright-core');
const { pathToFileURL } = require('node:url');
const path = require('node:path');
const fs = require('node:fs');
(async () => {
  const browser = await chromium.launch({ executablePath: process.env.BROWSER_PATH || 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', headless: true });
  const page = await browser.newPage();
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  await page.goto(pathToFileURL(path.join(__dirname, 'index.html')).href);
  await page.locator('img').evaluateAll(images => images.forEach(img => img.loading = 'eager'));
  await page.waitForFunction(() => [...document.images].every(img => img.complete && img.naturalWidth));
  await page.setViewportSize({ width: 1440, height: 1000 });
  await page.screenshot({ path: path.join(__dirname, 'preview-desktop.png'), fullPage: true });
  await page.locator('#demo-toggle').click();
  if (await page.locator('#demo-toggle').getAttribute('aria-pressed') !== 'true') throw Error('Demo did not start');
  await page.locator('#demo-toggle').click();
  if (await page.locator('#demo-toggle').getAttribute('aria-pressed') !== 'false') throw Error('Demo did not restore');
  await page.locator('#price-button').click();
  if (!await page.locator('#purchase-status').isVisible()) throw Error('Pricing notice absent');
  await page.locator('.screenshot-button').first().click();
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
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto(pathToFileURL(path.join(__dirname, 'index.html')).href);
  await page.locator('img').evaluateAll(images => images.forEach(img => img.loading = 'eager'));
  await page.waitForFunction(() => [...document.images].every(img => img.complete && img.naturalWidth));
  await page.screenshot({ path: path.join(__dirname, 'preview-mobile.png'), fullPage: true });
  const broken = await page.locator('img').evaluateAll(images => images.filter(img => !img.complete || !img.naturalWidth).map(img => img.src));
  if (broken.length || errors.length) throw Error(JSON.stringify({ broken, errors }));
  fs.writeFileSync(path.join(__dirname, 'VALIDATION.txt'), 'Passed in local headless Microsoft Edge: JavaScript parse; demo start/restore; pricing notice; screenshot dialog and Escape; FAQ disclosure; no horizontal overflow at 360, 390, 768, 1024 and 1440px; images loaded; no page script errors. Desktop and mobile screenshots saved.\n');
  await browser.close();
  console.log('Marketing page checks passed.');
})().catch(error => { console.error(error); process.exitCode = 1; });
