(() => {
  const reduce = matchMedia('(prefers-reduced-motion: reduce)').matches;

  // Interactive desktop illustration. It changes this page only.
  const screen = document.getElementById('screen');
  const caption = document.getElementById('demo-caption');
  const tabs = [...document.querySelectorAll('.tabs [role=tab]')];
  const captions = {
    before: 'Your desktop, just before you share it. Pick a tab to see what Poise does.',
    recording: 'One click: icons, other apps and stray dings gone, the mic muted, a calm backdrop behind your slides.',
    backdrop: 'Just the window you’re showing, on a colour, gradient, mesh or photo. Try a look in the panel.',
    spotlight: 'Pointer Spotlight dims everything but the spot you’re pointing at. Move your pointer over the screen.',
    keyboard: 'Keys do nothing while you wipe them down. Press Esc five times to unlock, just like the app.',
    restored: 'Stop, and every setting Poise changed goes back the way it was, in reverse order.'
  };
  let escCount = 0;
  let touched = false;
  function setScene(scene, fromUser) {
    if (fromUser) touched = true;
    screen.dataset.scene = scene;
    tabs.forEach(t => t.setAttribute('aria-selected', String(t.dataset.scene === scene)));
    caption.textContent = captions[scene];
    screen.querySelector('.pp-mode-state').textContent = scene === 'recording' ? 'On · 6 changes' : '6 things, one click';
    screen.querySelector('.pp-start').textContent = scene === 'recording' ? 'Stop' : 'Start';
    screen.querySelector('.pp-count').textContent = scene === 'recording' ? '6 on' : scene === 'backdrop' ? '3 on' : '0 on';
    escCount = 0; paintEsc();
  }
  tabs.forEach(t => t.addEventListener('click', () => setScene(t.dataset.scene, true)));
  // Arrow keys move between tabs, as for any tab list.
  document.querySelector('.tabs').addEventListener('keydown', e => {
    const i = tabs.indexOf(document.activeElement);
    if (i < 0 || !['ArrowLeft', 'ArrowRight'].includes(e.key)) return;
    const next = tabs[(i + (e.key === 'ArrowRight' ? 1 : tabs.length - 1)) % tabs.length];
    next.focus(); next.click(); e.preventDefault();
  });
  screen.querySelector('.pp-start').addEventListener('click', () => setScene(screen.dataset.scene === 'recording' ? 'restored' : 'recording', true));

  const looks = [...screen.querySelectorAll('.look')];
  function setLook(look) { screen.dataset.look = look; looks.forEach(b => b.setAttribute('aria-pressed', String(b.dataset.look === look))); }
  looks.forEach(b => b.addEventListener('click', () => { touched = true; setLook(b.dataset.look); }));
  setLook('mesh');

  // Spotlight follows the pointer, and drifts by itself until the pointer arrives.
  let pointerInside = false, t0 = performance.now();
  screen.addEventListener('pointermove', e => {
    const r = screen.getBoundingClientRect();
    pointerInside = true;
    screen.style.setProperty('--x', ((e.clientX - r.left) / r.width * 100).toFixed(2) + '%');
    screen.style.setProperty('--y', ((e.clientY - r.top) / r.height * 100).toFixed(2) + '%');
  });
  screen.addEventListener('pointerleave', () => { pointerInside = false; });
  (function drift(now) {
    if (!reduce && screen.dataset.scene === 'spotlight' && !pointerInside) {
      const t = (now - t0) / 1000;
      screen.style.setProperty('--x', (50 + Math.cos(t * .7) * 16).toFixed(2) + '%');
      screen.style.setProperty('--y', (44 + Math.sin(t * 1.1) * 12).toFixed(2) + '%');
    }
    requestAnimationFrame(drift);
  })(t0);

  // Keyboard lock: five presses of Esc unlock it.
  const dots = [...screen.querySelectorAll('.esc-dots i')];
  function paintEsc() { dots.forEach((d, i) => d.classList.toggle('hit', i < escCount)); }
  document.addEventListener('keydown', e => {
    if (e.key !== 'Escape' || screen.dataset.scene !== 'keyboard' || document.querySelector('dialog[open]')) return;
    escCount++; paintEsc();
    if (escCount >= 5) setTimeout(() => { setScene('recording', true); caption.textContent = 'Unlocked. Five presses of Esc, and your keyboard is back.'; }, 250);
  });

  // Play the main idea once, unless the visitor gets there first.
  setScene('before');
  if (!reduce) {
    const io = new IntersectionObserver(entries => {
      if (!entries[0].isIntersecting) return;
      io.disconnect();
      setTimeout(() => { if (!touched) setScene('recording'); }, 1100);
    }, { threshold: .55 });
    io.observe(screen);
  }

  // Feature list: swaps the real screenshot beside it.
  const shots = {
    panel: { src: 'assets/poise-panel.png', alt: 'The Poise panel listing Recording Mode and switches such as Dark Mode, Keep Awake and Hide Desktop Icons', w: 430, h: 730 },
    backdrop: { src: 'assets/poise-backdrop.png', alt: 'Backdrop options in Poise: look, colour swatches, custom colours, picture, direction, blur and a timer', w: 430, h: 730 },
    settings: { src: 'assets/poise-settings.png', alt: 'Recording Mode settings in Poise, with a checklist of what it changes', w: 840, h: 700 }
  };
  const shot = document.getElementById('shot');
  const featureTabs = [...document.querySelectorAll('.feature-list [role=tab]')];
  featureTabs.forEach(b => b.addEventListener('click', () => {
    featureTabs.forEach(x => x.setAttribute('aria-selected', String(x === b)));
    const s = shots[b.dataset.shot];
    shot.style.opacity = 0;
    setTimeout(() => { shot.src = s.src; shot.alt = s.alt; shot.width = s.w; shot.height = s.h; shot.classList.toggle('wide', s.w > s.h); shot.style.opacity = 1; }, reduce ? 0 : 180);
  }));

  // Screenshot viewer.
  const dialog = document.getElementById('image-dialog');
  const dialogImage = document.getElementById('dialog-image');
  document.getElementById('shot-button').addEventListener('click', () => {
    dialogImage.src = shot.src; dialogImage.alt = shot.alt; dialog.showModal();
  });
  dialog.addEventListener('click', e => { if (e.target === dialog) dialog.close(); });

  // Switch catalogue, matching the app.
  const switches = [
    ['desktopIcons', 'Hide Desktop Icons', '▦', '#42C7BE', 'click', 'Clears the files and folders off your desktop. Your files stay exactly where they are.', true],
    ['otherApps', 'Hide Other Apps', '▤', '#65A8FF', 'click', 'Minimises every app except the one you’re showing. Only the windows Poise minimised come back.', false],
    ['backdrop', 'Backdrop', '▣', '#B38AFF', 'click', 'A colour, gradient, mesh, your wallpaper or a photo behind the window you show.', true],
    ['microphone', 'Mute Microphone', '♩', '#FF898D', 'click', 'Mutes your default microphone and the one call apps use. Unmutes the same ones afterwards, even if the default changes.', false],
    ['alertSounds', 'Mute Alert Sounds', '♪', '#FFCD73', 'click', 'Silences Windows dings and chimes. Music, videos and calls keep playing.', true],
    ['keepAwake', 'Keep Awake', '☕', '#FFAB56', 'click', 'Keeps the screen on and the PC awake, on a timer or until you stop it.', true],
    ['darkMode', 'Dark Mode', '◐', '#B49EFF', 'click', 'Switches Windows and supported apps to a dark appearance, and back.', false],
    ['dock', 'Hide Taskbar', '▁', '#6EC9EF', 'click', 'Tucks the taskbar away until you move to the screen edge.', false],
    ['spotlight', 'Pointer Spotlight', '⌖', '#FF96CA', 'click', 'Dims the screen around your pointer so viewers can follow it. Circle, square, rectangle or band.', false],
    ['keyboardLock', 'Lock Keyboard', '⌨', '#BFE963', 'click', 'Ignores ordinary key presses while you clean. Press Esc five times, or click Unlock, to finish.', false],
    ['screenSaver', 'Screen Saver', '▧', '#FF8CBD', 'once', 'Starts your Windows screen saver right now, from the panel.', false],
    ['doNotDisturb', 'Do Not Disturb', '☽', '#A68EFF', 'settings', 'Windows keeps this one to itself. Poise opens your notification settings in one click.', false],
    ['nightShift', 'Night light', '☾', '#FFBD63', 'settings', 'Opens Windows Night light settings for warmer colours in the evening.', false],
    ['menuBar', 'Tray Icons', '☰', '#A8ACEF', 'settings', 'Opens taskbar settings, where Windows lets you choose notification-area icons.', false],
    ['trueTone', 'Adaptive Color', '◉', '#FFB66C', 'settings', 'Opens display settings for colour adjustments your hardware supports.', false],
    ['airPods', 'Headphones', '♫', '#80DFBB', 'settings', 'Opens Bluetooth settings to connect your headphones.', false]
  ];
  const kinds = { click: 'One click', once: 'One-time action', settings: 'Opens Settings' };
  const grid = document.getElementById('switch-grid');
  const sdIcon = document.getElementById('sd-icon'), sdName = document.getElementById('sd-name'), sdKind = document.getElementById('sd-kind'), sdText = document.getElementById('sd-text');
  function showSwitch(i) {
    const [, name, glyph, color, kind, text, recording] = switches[i];
    grid.querySelectorAll('.sw-tile').forEach((b, j) => b.setAttribute('aria-pressed', String(i === j)));
    sdIcon.textContent = glyph; sdIcon.style.setProperty('--c', color);
    sdName.textContent = name; sdKind.textContent = kinds[kind]; sdKind.className = 'chip' + (kind === 'settings' ? ' settings' : '');
    sdText.textContent = text + (recording ? ' Part of Recording Mode out of the box.' : '');
  }
  switches.forEach(([id, name, glyph, color, kind], i) => {
    const b = document.createElement('button');
    b.type = 'button'; b.className = 'sw-tile'; b.dataset.kind = kind; b.setAttribute('role', 'listitem'); b.setAttribute('aria-pressed', 'false');
    b.innerHTML = `<span class="sw-icon" aria-hidden="true" style="--c:${color}">${glyph}</span><span><b>${name}</b><small>${kinds[kind]}</small></span>`;
    b.addEventListener('click', () => showSwitch(i));
    grid.appendChild(b);
  });
  showSwitch(0);

  // Pricing notice. There is no checkout yet.
  const priceButton = document.getElementById('price-button');
  const status = document.getElementById('purchase-status');
  priceButton.addEventListener('click', () => { status.hidden = false; priceButton.setAttribute('aria-expanded', 'true'); });

  // Copy the example command.
  document.querySelectorAll('.copy').forEach(b => b.addEventListener('click', async () => {
    try { await navigator.clipboard.writeText(document.getElementById(b.dataset.copy).textContent); b.textContent = 'Copied'; }
    catch { b.textContent = 'Select to copy'; }
    setTimeout(() => { b.textContent = 'Copy'; }, 1600);
  }));
})();
