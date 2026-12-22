// React owns the scoreboard. Reattach answers if it replaces a player card during review.
const showUniqueAnswers = (() => {
    let entries;
    const observer = new MutationObserver(render);

    function render() {
        const board = document.querySelector('.playersAndTable');
        if (!board) return;
        const cards = board.querySelectorAll('.gamePlayers .gamePlayer .playerInfo');
        let strip = board.querySelector('.si-answer-strip');
        if (cards.length) strip?.remove();
        else if (!strip) {
            // When the usual score panel is disabled, show names just for this review.
            strip = document.createElement('div');
            strip.className = 'si-answer-strip';
            for (const entry of entries) {
                const card = document.createElement('div');
                card.textContent = entry.name;
                strip.append(card);
            }
            board.prepend(strip);
        }

        const targets = cards.length ? cards : strip.children;
        Array.from(targets).forEach((card, index) => {
            const entry = entries[index];
            let line = card.querySelector('.si-answer');
            if (!entry) {
                line?.remove();
                return;
            }
            if (!line) {
                line = document.createElement('div');
                line.className = 'si-answer';
                const name = card.querySelector('.name');
                if (name) name.after(line);
                else card.append(line);
            }
            const answer = entry.answer.trim() || '—';
            if (line.textContent !== answer) line.textContent = answer;
            line.style.color = entry.color || '#FFFFFF';
            line.title = answer;
        });
    }

    return data => {
        observer.disconnect();
        entries = data.entries;
        document.documentElement.classList.toggle('si-review', !!entries?.length);
        if (!entries?.length) {
            document.querySelectorAll('.si-answer, .si-answer-strip').forEach(node => node.remove());
            return;
        }
        render();
        observer.observe(document.getElementById('reactHost'), { childList: true, subtree: true });
    };
})();

// A late press is transient. Keep the original deadline when React replaces the score panel.
const lateBuzz = (() => {
    const notices = new Map();
    const observer = new MutationObserver(render);
    const tray = document.createElement('div');
    tray.className = 'si-late-tray';

    function render() {
        const names = document.querySelectorAll('.gamePlayers .gamePlayer .playerInfo > .name');
        for (const [index, { line, name, message }] of notices) {
            const target = names[index]?.title === name ? names[index] : null;
            if (target && target.nextElementSibling === line || !target && line.parentNode === tray) continue;
            line.textContent = target ? message : name + ' · ' + message;
            if (target) target.after(line);
            else tray.append(line);
        }
        if (tray.childElementCount && !tray.isConnected) document.body.append(tray);
        if (!tray.childElementCount) tray.remove();
    }

    function remove(index) {
        const notice = notices.get(index);
        if (!notice) return;
        notice.fade.cancel();
        notice.line.remove();
        notices.delete(index);
        if (!tray.childElementCount) tray.remove();
        if (!notices.size) observer.disconnect();
    }

    function show({ index, name, lateMs }) {
        remove(index);
        const line = document.createElement('div');
        line.className = 'si-late-buzz';
        const message = lateMs === 0 ? 'Нажал менее чем на 1 мс позже' : 'Нажал на ' + lateMs + ' мс позже';
        // A single animation follows the node between cards and the fallback tray.
        // Remove it only after the final transparent frame, even during stage transitions.
        const fade = line.animate([{ opacity: 1 }, { opacity: 0 }], {
            delay: 3000, duration: 2000, easing: 'linear', fill: 'both'
        });
        fade.onfinish = () => {
            if (notices.get(index)?.line === line) remove(index);
        };
        notices.set(index, { line, name, message, fade });
        render();
        observer.observe(document.getElementById('reactHost'), { childList: true, subtree: true, attributes: true, attributeFilter: ['title'] });
    }

    return { show };
})();
