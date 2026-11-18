(() => {
  // Desktop illustration: play gets the screen ready, then the same button puts it back. Page only.
  const screen = document.getElementById('screen');
  const play = document.getElementById('play');
  const caption = document.getElementById('stage-caption');
  play.addEventListener('click', () => {
    const ready = screen.dataset.scene !== 'ready';
    screen.dataset.scene = ready ? 'ready' : 'before';
    play.setAttribute('aria-label', ready ? 'Put it back: restore the desktop' : 'Play: see Poise get the screen ready');
    caption.textContent = ready
      ? 'One click: icons and other apps gone, the mic muted, a calm backdrop behind your slides.'
      : 'And back again. Everything Poise changed is restored, in reverse order.';
  });

  // Screenshot viewer.
  const dialog = document.getElementById('image-dialog');
  const big = document.getElementById('dialog-image');
  document.querySelectorAll('.shot').forEach(b => b.addEventListener('click', () => {
    const img = b.querySelector('img'); big.src = b.dataset.full; big.alt = img.alt; dialog.showModal();
  }));
  dialog.addEventListener('click', e => { if (e.target === dialog) dialog.close(); });

  // There is no checkout yet; say so.
  const button = document.getElementById('price-button');
  const status = document.getElementById('purchase-status');
  button.addEventListener('click', () => { status.hidden = false; button.setAttribute('aria-expanded', 'true'); });

  document.querySelectorAll('.copy').forEach(b => b.addEventListener('click', async () => {
    try { await navigator.clipboard.writeText(document.getElementById(b.dataset.copy).textContent); b.textContent = 'Copied'; }
    catch { b.textContent = 'Select to copy'; }
    setTimeout(() => { b.textContent = 'Copy'; }, 1600);
  }));
})();
