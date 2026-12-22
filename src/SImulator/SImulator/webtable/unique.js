// The local board bridge sends this snapshot only after submissions close.
function showUniqueAnswers({ title, entries }) {
    document.getElementById('si-unique')?.remove();
    if (!entries?.length) return;

    const board = document.createElement('section');
    board.id = 'si-unique';
    board.style.cssText = 'position:fixed;inset:0;z-index:99990;overflow:auto;box-sizing:border-box;' +
        'background:linear-gradient(135deg,#101d49,#090f28);color:white;padding:5vh 6vw;' +
        'font:500 clamp(16px,3vmin,48px)/1.2 system-ui,sans-serif;text-align:left';
    const heading = document.createElement('div');
    heading.textContent = title;
    heading.style.cssText = 'font-size:1.45em;font-weight:700;margin-bottom:4vh';
    board.append(heading);

    const grid = document.createElement('div');
    grid.style.cssText = 'display:grid;gap:1.5vmin;grid-template-columns:repeat(' +
        (entries.length > 3 && innerWidth > 700 ? 2 : 1) + ',minmax(0,1fr))';
    board.append(grid);
    for (const { name, answer, count, color } of entries) {
        const card = document.createElement('div');
        card.style.cssText = 'background:#ffffff0e;border-radius:1.4vmin;border-left:.55vmin solid transparent;' +
            'padding:1.6vmin 2vmin;overflow-wrap:anywhere;min-width:0';
        const player = document.createElement('div');
        player.style.cssText = 'font-size:.8em;color:#c6d2f1;margin-bottom:.4em';
        player.textContent = name;
        const text = document.createElement('div');
        text.style.fontWeight = '700';
        text.textContent = count ? answer : '—';
        if (color) {
            card.style.borderColor = text.style.color = color;
            card.style.backgroundColor = color + '18';
            const badge = document.createElement('span');
            badge.style.cssText = 'float:right;font-weight:700';
            badge.style.color = color;
            badge.textContent = '×' + count;
            player.prepend(badge);
        }
        card.append(player, text);
        grid.append(card);
    }
    document.body.append(board);
    // Fit large teams first. Very long submissions remain readable by scrolling.
    let size = parseFloat(getComputedStyle(board).fontSize);
    while (board.scrollHeight > board.clientHeight && size > 16) {
        board.style.fontSize = (--size) + 'px';
    }
}
