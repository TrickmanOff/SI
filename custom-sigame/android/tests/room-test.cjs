'use strict';
// Run against a fresh, isolated game only. This takes over the host slot.
delete process.env.DEBUG;
delete process.env.PWDEBUG;
const { chromium } = require('playwright-core');
const { ROOM_URL, HOST_PIN } = process.env;
for (const key of ['ROOM_URL','HOST_PIN']) delete process.env[key];
let step = 'configuration';
let pageError = false;
const names = ['Анна', 'Борис', 'Вера', 'Глеб'];
async function screen(browser, width, height) {
    const mobile = width < 600;
    const page = await browser.newPage({
        locale:'ru-RU', viewport:{width, height}, isMobile:mobile,
        hasTouch:mobile, reducedMotion:'reduce',
    });
    page.on('pageerror', () => { pageError = true; });
    page.setDefaultTimeout(12000);
    await page.goto(new URL(mobile ? '/' : '/?host', ROOM_URL).href, {waitUntil:'domcontentloaded'});
    return page;
}
function check(value) {
    if (!value) throw new Error();
}
async function checkLayout(pages) {
    for (const page of pages) {
        check(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1));
    }
}
async function run() {
    check(ROOM_URL && HOST_PIN);
    step = 'Chrome launch';
    const browser = await chromium.launch({channel:'chrome'});
    try {
        step = 'opening room on five devices';
        const [host,...players] = await Promise.all([[1280,850],[320,640],[375,667],[390,844],[412,915]]
            .map(([width,height]) => screen(browser,width,height)));
        await checkLayout([host,...players]);
        await play(host, players);
        step = 'checking for browser errors';
        check(!pageError);
    } finally {
        await browser.close();
    }
}
run().then(() => console.log('PASS: host and four players')).catch(() => {
    console.error('FAIL:',step);
    process.exitCode = 1;
});
async function login(page, name) {
    if (name) await page.locator('[name=name]').fill(name);
    if (name) check(await page.locator('[name=pin]').count()===0);
    else await page.locator('[name=pin]').fill(HOST_PIN);
    await page.locator('#login button').click();
    await page.locator('#stage').waitFor();
}
async function play(host, players) {
    const all = [host,...players];
    step = 'host login';
    await login(host);
    await host.locator('#start').waitFor();
    step = 'player login and roster';
    await Promise.all(players.map((p,i)=>login(p,names[i])));
    await host.locator('#count').filter({hasText:/4$/}).waitFor();
    step = 'start unique round';
    await host.locator('[name=mode]').selectOption('unique');
    await host.locator('[name=price]').fill('100');
    await host.locator('[name=prompt]').fill('Назовите страну СНГ');
    await host.locator('#startButton').click();
    const answers = ['Россия','Беларусь','бЕЛАРУСЬ','Украина'];
    step = 'four text responses';
    await Promise.all(players.map(async (p,i)=>{
        await p.locator('#send [name=value]').fill(answers[i]);
        await p.locator('#send button').click();
        await p.locator('#stage .ok').waitFor();
    }));
    await host.locator('#progress').filter({hasText:'4 из 4'}).waitFor();
    await checkLayout(all);
    step = 'review and automatic grouping';
    await host.locator('[data-action=close]').click();
    const group = name => host.locator('#stage .entry.stack').filter({hasText:name});
    const award = host.locator('[data-action=award]');
    await group('Борис').filter({hasText:'Вера'}).locator('[data-action=split]').waitFor();
    check(await host.locator('.pick').count()===3 && await award.isDisabled());
    step = 'split duplicate and regroup manually';
    await group('Борис').locator('[data-action=split]').click();
    check(await host.locator('.pick').count()===4);
    for (const user of ['Борис','Вера']) await group(user).locator('.pick').check();
    await host.locator('#merge').click();
    await group('Вера').filter({hasText:'Борис'}).locator('.tag').waitFor();
    step = 'host verdicts and preview';
    await group('Россия').locator('[data-action=yes]').click();
    check(await award.isDisabled());
    await group('Украина').locator('[data-action=no]').click();
    check(await host.locator('#stage .entry b.ok').innerText()==='Анна');
    step = 'check scores across all five devices';
    await award.click();
    await Promise.all(all.map(async page=>{
        await page.getByText('Итоги вопроса').waitFor();
        for (const [i,user] of names.entries()) {
            const score = page.locator('#scores .entry').filter({hasText:user}).locator('.score');
            check(await score.innerText()===(i===0?'100':'0'));
        }
        check(!(await page.locator('#notice').innerText()));
    }));
    step = 'checking result layout';
    await checkLayout(all);
}
