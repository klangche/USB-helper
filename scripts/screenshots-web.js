// Controlroom: Playwright shots of one URL, used by the web and url types.
// Env: BASE_URL, PATHS (JSON array), OUT_DIR. Run with NODE_PATH pointing at an install of playwright.
const { chromium } = require('playwright');
(async () => {
  const b = await chromium.launch();
  const p = await b.newPage({ viewport: { width: 1280, height: 800 }, deviceScaleFactor: 2 });
  for (const path of JSON.parse(process.env.PATHS || '["/"]')) {
    await p.goto(process.env.BASE_URL.replace(/\/$/, '') + path, { waitUntil: 'networkidle' });
    const name = (path === '/' ? 'home' : path.replace(/[^a-z0-9]+/gi, '-').replace(/^-|-$/g, '')).toLowerCase();
    await p.screenshot({ path: `${process.env.OUT_DIR}/web-${name}.png`, fullPage: true });
  }
  await b.close();
})();
