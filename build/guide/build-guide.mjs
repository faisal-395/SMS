// Builds docs/user-guide/user-guide.pdf from user-guide.md (Markdown → HTML → PDF with headless Chromium).
// Usage: cd build/guide && npm install && node build-guide.mjs
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { createRequire } from 'node:module';
import { marked } from 'marked';

const here = dirname(fileURLToPath(import.meta.url));
const guideDir = resolve(here, '../../docs/user-guide');
const { chromium } = createRequire(import.meta.url)('playwright');

let md = readFileSync(join(guideDir, 'user-guide.md'), 'utf8').replace(/^---[\s\S]*?---\s*/, '');
const body = marked.parse(md);

const html = `<!DOCTYPE html><html><head><meta charset="utf-8"><title>SchoolMS User Guide</title>
<style>
  @page { size: A4; margin: 18mm 16mm 20mm; }
  body { font-family: "Segoe UI", Roboto, "Noto Sans", Arial, sans-serif; font-size: 10.5pt; line-height: 1.5; color: #1f2933; }
  h1 { font-size: 24pt; color: #1b4f8a; margin: 0 0 4mm; }
  h2 { font-size: 15pt; color: #1b4f8a; border-bottom: 2px solid #d6e2f0; padding-bottom: 2mm; margin-top: 9mm; break-after: avoid; }
  h2:not(:first-of-type) { break-before: page; }
  h3 { font-size: 12pt; margin: 6mm 0 2mm; break-after: avoid; }
  hr { display: none; }
  table { border-collapse: collapse; width: 100%; margin: 3mm 0; font-size: 9.5pt; break-inside: avoid; }
  th, td { border: 1px solid #d0d7de; padding: 1.6mm 2.4mm; text-align: left; vertical-align: top; }
  th { background: #eef3f9; }
  code { background: #f2f4f7; padding: 0 1mm; border-radius: 2px; font-size: 9.5pt; }
  img { display: block; max-width: 100%; max-height: 95mm; margin: 3mm auto; border: 1px solid #d0d7de; border-radius: 4px; break-inside: avoid; }
  li { margin: 1mm 0; }
  p, li { orphans: 3; widows: 3; }
</style></head><body>${body}</body></html>`;

const htmlPath = join(guideDir, 'user-guide.html');
writeFileSync(htmlPath, html);
const browser = await chromium.launch();
const page = await browser.newPage();
await page.goto(pathToFileURL(htmlPath).href, { waitUntil: 'load' });
await page.pdf({
  path: join(guideDir, 'user-guide.pdf'), format: 'A4', printBackground: true,
  displayHeaderFooter: true, headerTemplate: '<span></span>',
  footerTemplate: '<div style="font-size:8px;width:100%;text-align:center;color:#777">SchoolMS User Guide · page <span class="pageNumber"></span> of <span class="totalPages"></span></div>',
  margin: { top: '18mm', bottom: '20mm', left: '16mm', right: '16mm' },
});
await browser.close();
console.log('Wrote', join(guideDir, 'user-guide.pdf'));
