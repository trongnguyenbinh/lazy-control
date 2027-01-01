// Small extras for the pictures. Every page reads the same without this file.
(function () {
  var d = document;
  var scene = d.querySelector('.scene');

  // The loop of the desk stops while it is off the screen.
  if (scene && 'IntersectionObserver' in window) {
    new IntersectionObserver(function (e) {
      scene.classList.toggle('off', !e[e.length - 1].isIntersecting);
    }).observe(scene);
  }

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
  tilt(d.querySelector('.hero'), d.querySelector('.world'));
  tilt(d.querySelector('.band'), d.querySelector('.tile img, .digits'));

  // Over the desk, the pointer of the visitor moves the pointer in the picture,
  // from one screen over the edge into the other.
  if (!scene) return;
  var hint = d.querySelector('.hint');
  if (hint) hint.hidden = false;
  var su = scene.querySelector('.ubu .screen'), sm = scene.querySelector('.mac .screen');
  var pu = su.querySelector('.ptr'), pm = sm.querySelector('.ptr');
  var pad = scene.querySelector('.pad'), dot = pad.querySelector('.dot');
  function part(v, a, b) { return Math.min(1, Math.max(0, (v - a) / (b - a))); }

  scene.addEventListener('pointermove', function (e) {
    var a = su.getBoundingClientRect(), b = sm.getBoundingClientRect();
    var onU = e.clientX < (a.right + b.left) / 2;
    var r = onU ? a : b, s = onU ? su : sm;
    var fx = part(e.clientX, r.left, r.right), fy = part(e.clientY, r.top, r.bottom) * 0.9;
    scene.classList.add('live');
    scene.classList.toggle('on-ubu', onU);
    (onU ? pu : pm).style.transform = 'translate(' + fx * s.clientWidth + 'px,' + fy * s.clientHeight + 'px)';
    (onU ? pm : pu).style.transform = 'translate(-9em,0)';
    dot.style.transform = 'translate(' + (onU ? fx : 1 + fx) / 2 * pad.clientWidth + 'px,' + fy * pad.clientHeight + 'px)';
  });
  scene.addEventListener('pointerleave', function () {
    scene.classList.remove('live', 'on-ubu');
    pu.style.transform = pm.style.transform = dot.style.transform = '';
  });
})();
