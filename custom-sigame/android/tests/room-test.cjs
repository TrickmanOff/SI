'use strict';
// Run against a fresh, isolated game only. This uses the host slot.
delete process.env.DEBUG;
delete process.env.PWDEBUG;
const { chromium } = require('playwright-core');
const { ROOM_URL } = process.env;
delete process.env.ROOM_URL;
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
    check(ROOM_URL);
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
    check(await page.locator('[name=pin]').count()===0);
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
    step = 'first response visible to host during collection';
    async function submit(p,i) {
        await p.locator('#send [name=value]').fill(answers[i]);
        await p.locator('#send button').click();
        await p.locator('#stage .ok').waitFor();
    }
    await submit(players[0],0);
    const live = host.locator('#liveAnswers .entry');
    await live.filter({hasText:names[0]}).filter({hasText:answers[0]}).waitFor();
    check(await live.count()===1);
    step = 'live answers update for host only';
    await Promise.all(players.slice(1).map((p,i)=>submit(p,i+1)));
    await host.locator('#progress').filter({hasText:'4 из 4'}).waitFor();
    check(await live.count()===4);
    for (const [i,p] of players.entries()) {
        check(await live.filter({hasText:names[i]}).locator('b').textContent()===answers[i]);
        check(await p.locator('#liveAnswers').count()===0);
        check(!(await p.locator('#stage').innerText()).includes(answers[0]));
    }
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
