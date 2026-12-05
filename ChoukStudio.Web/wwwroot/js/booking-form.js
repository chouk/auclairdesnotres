// Booking form: focus moves to the error summary (R.8 §11) and the submit button
// shows "Envoi…" while sending (double submission prevented). Validation stays server-side.
const summary = document.querySelector('[data-error-summary]');
if (summary) summary.focus();

const form = document.querySelector('[data-booking-form]');
if (form) {
  form.addEventListener('submit', () => {
    const button = form.querySelector('button[type="submit"]');
    if (!button) return;
    const label = button.querySelector('.btn-submit__label');
    if (label && button.dataset.sending) label.textContent = button.dataset.sending;
    // Disable after the submit event so the form data is still sent.
    setTimeout(() => { button.disabled = true; }, 0);
  });
}
