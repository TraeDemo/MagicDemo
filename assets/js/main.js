/* MagicDemo — interactions */
(() => {
  'use strict';

  const prefersReduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;

  /* ---------- Sticky nav ---------- */
  const nav = document.getElementById('nav');
  const onScroll = () => {
    nav.classList.toggle('is-stuck', window.scrollY > 24);
  };
  onScroll();
  window.addEventListener('scroll', onScroll, { passive: true });

  /* ---------- Scroll reveal (fails open) ---------- */
  const revealItems = document.querySelectorAll('.reveal');
  if ('IntersectionObserver' in window && !prefersReduced) {
    const io = new IntersectionObserver((entries) => {
      entries.forEach((entry) => {
        if (!entry.isIntersecting) return;
        entry.target.classList.add('is-in');
        io.unobserve(entry.target);
      });
    }, { threshold: 0.12, rootMargin: '0px 0px -8% 0px' });

    revealItems.forEach((el, i) => {
      el.style.transitionDelay = `${Math.min(i % 4, 3) * 70}ms`;
      io.observe(el);
    });
  } else {
    revealItems.forEach((el) => el.classList.add('is-in'));
  }

  /* ---------- Hero dust ---------- */
  const canvas = document.getElementById('dust');
  if (canvas && !prefersReduced) {
    const ctx = canvas.getContext('2d');
    let width = 0;
    let height = 0;
    let dpr = 1;
    let particles = [];
    let raf = 0;

    const seed = () => {
      const count = Math.round(Math.min(90, Math.max(28, width / 16)));
      particles = Array.from({ length: count }, () => ({
        x: Math.random() * width,
        y: Math.random() * height,
        r: Math.random() * 1.4 + 0.3,
        vy: -(Math.random() * 0.16 + 0.03),
        vx: (Math.random() - 0.5) * 0.08,
        a: Math.random() * 0.4 + 0.08,
        tw: Math.random() * Math.PI * 2,
      }));
    };

    const resize = () => {
      dpr = Math.min(window.devicePixelRatio || 1, 2);
      width = canvas.clientWidth;
      height = canvas.clientHeight;
      canvas.width = Math.round(width * dpr);
      canvas.height = Math.round(height * dpr);
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      seed();
    };

    const draw = () => {
      ctx.clearRect(0, 0, width, height);
      for (const p of particles) {
        p.y += p.vy;
        p.x += p.vx;
        p.tw += 0.015;
        if (p.y < -6) { p.y = height + 6; p.x = Math.random() * width; }
        if (p.x < -6) p.x = width + 6;
        if (p.x > width + 6) p.x = -6;
        const alpha = p.a * (0.6 + 0.4 * Math.sin(p.tw));
        ctx.beginPath();
        ctx.arc(p.x, p.y, p.r, 0, Math.PI * 2);
        ctx.fillStyle = `rgba(224, 176, 106, ${alpha.toFixed(3)})`;
        ctx.fill();
      }
      raf = requestAnimationFrame(draw);
    };

    resize();
    window.addEventListener('resize', resize, { passive: true });
    draw();

    document.addEventListener('visibilitychange', () => {
      if (document.hidden) {
        cancelAnimationFrame(raf);
      } else {
        raf = requestAnimationFrame(draw);
      }
    });
  }

  /* ---------- Card trick ---------- */
  const deck = document.getElementById('deck');
  const say = document.getElementById('trickSay');
  const nextBtn = document.getElementById('trickNext');
  const resetBtn = document.getElementById('trickReset');
  const hint = document.getElementById('trickHint');

  const CARDS = [
    { rank: '7', suit: '♠' },
    { rank: 'Q', suit: '♥' },
    { rank: '3', suit: '♦' },
    { rank: 'K', suit: '♣' },
    { rank: '9', suit: '♠' },
    { rank: 'A', suit: '♥' },
    { rank: 'J', suit: '♦' },
  ];
  const RED = new Set(['♥', '♦']);
  const SPREAD_COPY = '随便挑一张，记住它，然后用手指点一下。';
  const PICKED_COPY = '记住了？别告诉我，也别再点别的牌。';
  const SHUFFLE_COPY = '牌已经洗过三遍，还是那七张。';
  const REVEAL_COPY = (card) => `你记住的那张，是 ${card.suit}${card.rank}。`;

  let picked = null;
  let busy = false;
  let nodes = [];

  const spread = () => {
    const w = deck.clientWidth || 620;
    const gap = Math.max(34, Math.min(74, w / 8.4));
    nodes.forEach((el, i) => {
      const offset = i - (nodes.length - 1) / 2;
      el.style.setProperty('--x', (offset * gap).toFixed(1));
      el.style.setProperty('--y', (Math.abs(offset) * 7).toFixed(1));
      el.style.setProperty('--r', (offset * 4.6).toFixed(1));
      el.style.zIndex = String(10 + i);
    });
  };

  const build = () => {
    deck.innerHTML = '';
    nodes = CARDS.map((card, i) => {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'pcard';
      btn.setAttribute('aria-pressed', 'false');
      btn.setAttribute('aria-label', `${card.suit}${card.rank}`);
      btn.dataset.index = String(i);
      btn.innerHTML = `
        <span class="pcard__inner">
          <span class="pcard__face">
            <span class="pcard__rank${RED.has(card.suit) ? ' is-red' : ''}">${card.rank}${card.suit}</span>
            <span class="pcard__suit${RED.has(card.suit) ? ' is-red' : ''}">${card.suit}</span>
          </span>
          <span class="pcard__back"></span>
        </span>
        <span class="pcard__note">记住这张</span>`;
      btn.addEventListener('click', () => pick(i));
      deck.appendChild(btn);
      return btn;
    });
    spread();
  };

  const reset = () => {
    picked = null;
    busy = false;
    nextBtn.disabled = true;
    nextBtn.hidden = false;
    resetBtn.hidden = true;
    hint.hidden = true;
    say.textContent = SPREAD_COPY;
    build();
  };

  const pick = (index) => {
    if (busy || picked === index) return;
    picked = index;
    nodes.forEach((el, i) => {
      el.classList.toggle('is-picked', i === index);
      el.classList.toggle('is-muted', i !== index);
      el.setAttribute('aria-pressed', i === index ? 'true' : 'false');
      el.style.zIndex = i === index ? '40' : String(10 + i);
    });
    say.textContent = PICKED_COPY;
    nextBtn.disabled = false;
  };

  const wait = (ms) => new Promise((r) => setTimeout(r, prefersReduced ? 0 : ms));

  const reveal = async () => {
    if (busy || picked === null) return;
    busy = true;
    nextBtn.disabled = true;
    const chosen = nodes[picked];

    say.textContent = SHUFFLE_COPY;

    nodes.forEach((el) => {
      el.classList.remove('is-picked', 'is-muted');
      el.classList.add('is-down');
    });
    await wait(680);

    nodes.forEach((el, i) => {
      el.style.setProperty('--x', ((i - 3) * 3).toFixed(1));
      el.style.setProperty('--y', '0');
      el.style.setProperty('--r', '0');
      el.style.zIndex = String(20 + i);
    });
    await wait(720);

    nodes.forEach((el) => {
      if (el !== chosen) {
        el.style.opacity = '0';
        el.style.transform = 'translate(0px, 18px) rotate(0deg) scale(0.92)';
      }
    });
    chosen.classList.add('is-out');
    chosen.classList.remove('is-down');
    await wait(160);

    say.textContent = REVEAL_COPY(CARDS[picked]);
    nextBtn.hidden = true;
    resetBtn.hidden = false;
    hint.hidden = false;
    busy = false;
    resetBtn.focus({ preventScroll: true });
  };

  if (deck) {
    reset();
    nextBtn.addEventListener('click', reveal);
    resetBtn.addEventListener('click', reset);
    window.addEventListener('resize', () => {
      if (picked === null) spread();
    }, { passive: true });
  }

  /* ---------- Booking form ---------- */
  const form = document.getElementById('bookingForm');
  const status = document.getElementById('formStatus');
  if (form) {
    const fields = form.elements;
    const submitBtn = form.querySelector('button[type="submit"]');

    form.addEventListener('submit', (event) => {
      event.preventDefault();
      const name = fields.name.value.trim();
      const contact = fields.contact.value.trim();
      const city = fields.city.value.trim();
      const date = fields.date.value;

      const firstEmpty = [fields.name, fields.contact, fields.city, fields.date]
        .find((field) => !field.value.trim());

      if (firstEmpty) {
        status.style.color = '#e08f7d';
        status.textContent = '还差一点：称呼、联系方式、城市和日期都填一下。';
        firstEmpty.focus();
        return;
      }

      status.style.color = '';
      status.textContent = `已收到，${name}。我们会在 24 小时内回信，确认 ${city} 的档期与节目单。`;
      submitBtn.textContent = '已发送 ✓';
      submitBtn.disabled = true;
    });
  }
})();
