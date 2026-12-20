import assert from 'node:assert/strict';
import { chromium } from 'playwright';

const origin = process.env.HNL_CAD_TEST_URL || 'http://127.0.0.1:4173';
const browser = await chromium.launch({executablePath: process.env.HNL_TEST_CHROMIUM || undefined});
try {
  for (const width of [320, 360, 393]) {
    const page = await browser.newPage({ viewport: { width, height: 800 }, isMobile: true, hasTouch: true });
    await page.addInitScript(() => localStorage.clear());
    await page.goto(origin);
    const cardList = page.locator('[data-cad-samples]');
    await cardList.waitFor();
    const cards = cardList.getByRole('button');
    assert.equal(await cards.count(), 3);
    const checkGeometry = async () => {
      const positions = await cards.evaluateAll(elements => elements.map(button => {
        const b = button.getBoundingClientRect();
        const title = button.querySelector('.truncate');
        const badge = button.querySelector('.whitespace-nowrap').getBoundingClientRect();
        return {
          left: b.left, right: b.right, badgeRight: badge.right,
          titleClipped: title.scrollWidth - title.clientWidth > 1,
          viewport: document.documentElement.clientWidth,
        };
      }));
      for (const p of positions) {
        assert(p.left >= 0 && p.right <= p.viewport + 1);
        assert(p.badgeRight <= p.right + 1);
        assert.equal(p.titleClipped, false);
      }
      assert.equal(await page.evaluate(() => document.documentElement.scrollWidth > innerWidth + 1), false);
    };
    await checkGeometry();
    assert.deepEqual(await cards.evaluateAll(elements=>elements.map(x=>x.querySelector('.truncate').textContent)),[
      'Nhà phố 5×14 m','Mặt bích Ø160','Nhà phố 2 tầng',
    ]);
    assert.equal(await page.locator('footer').count(), 0);
    const about = page.getByText('Giới thiệu',{exact:true});
    const libraries = page.getByText('Thư viện đọc tệp: LibreDWG, OpenSKP và WebIFC.', {exact:true});
    assert.equal(await libraries.isVisible(), false);
    await about.click();
    assert.equal(await libraries.isVisible(), true);
    await page.getByRole('button',{name:'VI',exact:true}).click();
    await page.getByRole('heading',{name:'Sample files'}).waitFor();
    await checkGeometry();
    await cards.first().click();
    await page.locator('canvas').first().waitFor({timeout:20000});
    console.log('PASS',width,'px: VI/EN titles and badges fit, About collapsed, sample still opens.');
    await page.close();
  }
  // Open the fixture through the application and inspect the actual Canvas pixels.
  const p = await browser.newPage({ viewport: { width: 393, height: 800 }, isMobile: true, hasTouch: true });
  await p.goto(origin);
  const loop=(r,flags)=>[92,flags,72,1,73,1,93,2,10,-r,20,0,42,1,10,r,20,0,42,1,97,0];
  const fixture=[0,'SECTION',2,'ENTITIES',0,'HATCH',8,'0',62,1,2,'SOLID',70,1,91,2,
    ...loop(10,3),...loop(3,2),75,0,76,1,98,0,0,'ENDSEC',0,'EOF'].join('\n')+'\n';
  await p.locator('input[type="file"]').setInputFiles({
    name:'curved-hatch.dxf',mimeType:'application/dxf',buffer:Buffer.from(fixture),
  });
  await p.getByTitle('Lưới',{exact:true}).click();
  await p.getByTitle('Vừa màn hình',{exact:true}).click();
  const actualRing = await p.waitForFunction(() => {
    const c = document.querySelector('canvas');
    if (!c) return false;
    const row = c.getContext('2d').getImageData(0, Math.floor(c.height / 2), c.width, 1).data;
    const red = [];
    for (let x=0;x<c.width;x++) {
      if (row[4*x] > row[4*x+1]+45 && row[4*x] > row[4*x+2]+45) red.push(x);
    }
    if (red.length < c.width/5) return false;
    const first=red[0], last=red.at(-1), center=Math.floor((first+last)/2);
    return { clearHole: !red.includes(center), outsideMargins: first>1 && last<c.width-2,
      bothSides: red.some(x=>x<center-5)&&red.some(x=>x>center+5) };
  },undefined,{timeout:10000});
  assert.deepEqual(await actualRing.jsonValue(),{clearHole:true,outsideMargins:true,bothSides:true});
  console.log('PASS Canvas DXF curved solid hatch paints ring, not the inner hole or the outside.');
  await p.close();
} finally {
  await browser.close();
}
