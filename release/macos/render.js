// Renders the dmg window's background. Usage, from the repository root: node release/macos/render.js (needs Playwright).
const path = require('path');
const { chromium } = require('playwright');
(async () => {
  const browser = await chromium.launch();
  for (const [scale, name] of [[1, 'background.png'], [2, 'background@2x.png']]) {
    const page = await browser.newPage({ viewport: { width: 720, height: 560 }, deviceScaleFactor: scale });
    await page.goto('file://' + path.join(__dirname, 'background.html'));
    await page.screenshot({ path: path.join(__dirname, name) });
  }
  await browser.close();
})();
