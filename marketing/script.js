'use strict';
const demo = document.querySelector('.desktop-demo');
const demoToggle = document.querySelector('#demo-toggle');
demoToggle.addEventListener('click', () => {
  const ready = demo.dataset.ready !== 'true';
  demo.dataset.ready = String(ready);
  demoToggle.setAttribute('aria-pressed', String(ready));
  demoToggle.textContent = ready ? 'Restore ↶' : 'Try it ↗';
  document.querySelector('.demo-state').textContent = ready ? 'Ready with Poise' : 'Before Poise';
});
document.querySelector('#price-button').addEventListener('click', event => {
  event.preventDefault();
  document.querySelector('#purchase-status').hidden = false;
});
const imageDialog = document.querySelector('#image-dialog');
document.querySelectorAll('[data-image]').forEach(button => {
  button.addEventListener('click', () => {
    const image = imageDialog.querySelector('img');
    image.src = button.dataset.image;
    image.alt = button.querySelector('img').alt;
    imageDialog.showModal();
  });
});
imageDialog.querySelector('button').addEventListener('click', () => imageDialog.close());
imageDialog.addEventListener('click', event => {
  if (event.target === imageDialog) {
    const bounds = imageDialog.getBoundingClientRect();
    if (event.clientX < bounds.left || event.clientX > bounds.right || event.clientY < bounds.top || event.clientY > bounds.bottom) imageDialog.close();
  }
});
document.querySelector('#year').textContent = new Date().getFullYear();
