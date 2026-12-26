// Renders the dmg window's background, and frames of the README picture into the folder given as argument (join them
// with animate.py). Usage, from the repository root: node release/macos/render.js <frames folder> (needs Playwright).
const path = require('path');
const { chromium } = require('playwright');
(async () => {
  const browser = await chromium.launch();
  for (const [scale, name] of [[1, 'background.png'], [2, 'background@2x.png']]) {
    const page = await browser.newPage({ viewport: { width: 720, height: 560 }, deviceScaleFactor: scale });
    await page.goto('file://' + path.join(__dirname, 'background.html'));
    await page.screenshot({ path: path.join(__dirname, name) });
  }
  const frames = process.argv[2];
  if (frames) {
    const page = await browser.newPage({ viewport: { width: 720, height: 592 }, deviceScaleFactor: 2 });
    await page.goto('file://' + path.join(__dirname, 'window.html'), { waitUntil: 'load' });
    for (let i = 0; i < 240; i++) {
      await page.evaluate(t => set(t), i / 20);
      await page.screenshot({ path: path.join(frames, String(i).padStart(3, '0') + '.png') });
    }
  }
  await browser.close();
})();
