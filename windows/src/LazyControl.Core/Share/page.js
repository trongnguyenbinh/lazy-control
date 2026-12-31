"use strict";
document.getElementById("copy").addEventListener("click", () => {
  const field = document.getElementById("text");
  const done = document.getElementById("done");
  field.focus();
  field.setSelectionRange(0, field.value.length);
  done.textContent = document.execCommand("copy") ? done.dataset.done : done.dataset.failed;
});
