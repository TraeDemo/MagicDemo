window.magicDemo = {
  // GitHub Pages 等静态托管在弱网下可能中断较大的 WASM 下载。
  // 限制并发、按“数据块停滞”超时，并对可恢复错误重试，避免启动画面永久卡住。
  createBlazorResourceLoader() {
    const maxConcurrent = 4;
    const maxAttempts = 5;
    const idleTimeoutMs = 45000;
    let active = 0;
    const waiters = [];

    function acquire() {
      if (active < maxConcurrent) {
        active += 1;
        return Promise.resolve();
      }
      return new Promise(resolve => waiters.push(resolve));
    }

    function release() {
      active -= 1;
      if (waiters.length > 0) {
        active += 1;
        waiters.shift()();
      }
    }

    function notifyRetry(attempt) {
      const subtitle = document.querySelector('.boot-subtitle');
      if (subtitle) subtitle.textContent = `网络较慢，正在重新加载运行时资源（第 ${attempt} 次重试）…`;
    }

    async function fetchResource(uri, integrity, cacheMode) {
      const controller = new AbortController();
      let timer;
      const armIdleTimeout = () => {
        clearTimeout(timer);
        timer = setTimeout(() => controller.abort(), idleTimeoutMs);
      };
      armIdleTimeout();
      try {
        const response = await fetch(uri, {
          signal: controller.signal,
          integrity: integrity || undefined,
          cache: cacheMode,
          credentials: 'same-origin'
        });
        if (!response.ok) {
          const error = new Error(`资源加载失败：HTTP ${response.status}`);
          error.status = response.status;
          throw error;
        }

        let body;
        if (response.body && typeof response.body.getReader === 'function') {
          const reader = response.body.getReader();
          const chunks = [];
          let total = 0;
          while (true) {
            const { done, value } = await reader.read();
            if (done) break;
            if (value) {
              chunks.push(value);
              total += value.byteLength;
              armIdleTimeout();
            }
          }
          body = new Uint8Array(total);
          let offset = 0;
          for (const chunk of chunks) {
            body.set(chunk, offset);
            offset += chunk.byteLength;
          }
        } else {
          body = await response.arrayBuffer();
        }

        const headers = new Headers();
        const contentType = response.headers.get('content-type');
        if (contentType) headers.set('content-type', contentType);
        return new Response(body, { status: response.status, statusText: response.statusText, headers });
      } finally {
        clearTimeout(timer);
      }
    }

    return function (type, name, uri, integrity) {
      // dotnetjs 必须同步返回 URL 并由运行时直接 import，不能包装成 Response/Promise。
      if (type === 'dotnetjs') return uri;
      return loadResource(uri, integrity, type);
    };

    async function loadResource(uri, integrity, type) {
      await acquire();
      try {
        let lastError;
        for (let attempt = 1; attempt <= maxAttempts; attempt += 1) {
          try {
            const cacheMode = type === 'dotnetwasm' || type === 'globalization' ? 'force-cache' : 'no-cache';
            return await fetchResource(uri, integrity, cacheMode);
          } catch (error) {
            lastError = error;
            const status = error && error.status;
            const permanent = status >= 400 && status < 500 && status !== 408 && status !== 429;
            if (permanent || attempt === maxAttempts) throw error;
            notifyRetry(attempt);
            const delay = Math.min(800 * (2 ** (attempt - 1)), 5000) + Math.floor(Math.random() * 300);
            await new Promise(resolve => setTimeout(resolve, delay));
          }
        }
        throw lastError || new Error('运行时资源加载失败');
      } finally {
        release();
      }
    };
  },
  storage: {
    get(key) { try { return localStorage.getItem(key); } catch { return null; } },
    set(key, value) { try { localStorage.setItem(key, value); } catch { /* storage may be full or disabled */ } },
    remove(key) { try { localStorage.removeItem(key); } catch { /* noop */ } }
  },
  downloadText(fileName, content) {
    const blob = new Blob([content], { type: 'text/plain;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url; a.download = fileName; document.body.appendChild(a); a.click(); a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  },
  clickFile(element) { if (element instanceof HTMLInputElement) element.click(); },
  async copyText(text) {
    try { await navigator.clipboard.writeText(text); }
    catch {
      const area = document.createElement('textarea');
      area.value = text; area.style.position = 'fixed'; area.style.opacity = '0';
      document.body.appendChild(area); area.select(); document.execCommand('copy'); area.remove();
    }
  }
};
