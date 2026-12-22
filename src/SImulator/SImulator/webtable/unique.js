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
