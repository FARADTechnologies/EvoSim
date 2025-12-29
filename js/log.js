// --- LOG SİSTEMİ ---
export function addLog(msg, type) {
    const panel = document.getElementById('log-panel');
    const entry = document.createElement('div');
    entry.className = 'log-entry ' + type;
    const time = new Date().toLocaleTimeString().split(' ')[0];
    entry.innerHTML = `<span class="log-time">[${time}]</span> ${msg}`;
    panel.prepend(entry);
    if (panel.children.length > 50) panel.lastChild.remove();
}

export function initLogPanel() {
    document.getElementById('log-toggle-btn').addEventListener('click', () => {
        const panel = document.getElementById('log-panel');
        panel.style.display = panel.style.display === 'block' ? 'none' : 'block';
    });
}
