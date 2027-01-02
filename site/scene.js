// Small extras for the pictures. Every page reads the same without this file.
(function () {
  var d = document;
  if (matchMedia('(prefers-reduced-motion: reduce)').matches ||
      !matchMedia('(hover: hover) and (pointer: fine)').matches) return;

  // A picture turns a little towards the pointer. The angles are in style.css.
  function tilt(area, el) {
    if (!area || !el) return;
    area.addEventListener('pointermove', function (e) {
      var r = area.getBoundingClientRect();
      el.style.setProperty('--mx', ((e.clientX - r.left) / r.width * 2 - 1).toFixed(3));
      el.style.setProperty('--my', ((e.clientY - r.top) / r.height * 2 - 1).toFixed(3));
    });
    area.addEventListener('pointerleave', function () {
      el.style.removeProperty('--mx');
      el.style.removeProperty('--my');
    });
  }
  tilt(d.querySelector('.band'), d.querySelector('.tile img, .digits'));

})();
