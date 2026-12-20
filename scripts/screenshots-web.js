// Controlroom: Playwright shots of one URL, used by the web and url types.
// Env: BASE_URL, PATHS (JSON array), OUT_DIR. Run with NODE_PATH pointing at an install of playwright.
// A PATHS entry is "/route" (whole page) or {"path": "/route", "name": "settings-dialog", "selector": ".dialog", "click": "#open"}:
// the optional click opens the changed view, and the selector crops the shot to the changed area (with padding).
const { chromium } = require('playwright');
const slug = (s) => s.replace(/[^a-z0-9]+/gi, '-').replace(/^-|-$/g, '').toLowerCase();
(async () => {
  const b = await chromium.launch();
  const p = await b.newPage({ viewport: { width: 1280, height: 800 }, deviceScaleFactor: 2 });
  for (const e of JSON.parse(process.env.PATHS || '["/"]')) {
    const o = typeof e === 'string' ? { path: e } : e;
    await p.goto(process.env.BASE_URL.replace(/\/$/, '') + o.path, { waitUntil: 'networkidle' });
    if (o.click) await p.click(o.click);
    const name = o.name ? slug(o.name) : (o.path === '/' ? 'home' : slug(o.path));
    const file = `${process.env.OUT_DIR}/web-${name}.png`;
    if (o.selector) {
      const box = await p.locator(o.selector).first().boundingBox();
      if (!box) throw new Error(`selector not found: ${o.selector}`);
      const pad = 24, x = Math.max(0, box.x - pad), y = Math.max(0, box.y - pad);
      await p.screenshot({ path: file, fullPage: true, clip: { x, y, width: box.width + 2 * pad, height: box.height + 2 * pad } });
    } else await p.screenshot({ path: file, fullPage: true });
  }
  await b.close();
})();
