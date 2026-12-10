// Nguồn duy nhất cho ssoAuthority: đọc từ /api/auth/session, fallback VITE_SSO_AUTHORITY.
let _cached = null;

const clean = (v) => String(v || '').trim().replace(/\/+$/, '');

export function envSsoAuthority() {
  return clean(typeof import.meta !== 'undefined' ? import.meta.env?.VITE_SSO_AUTHORITY : '');
}

export function getSsoAuthority() {
  if (_cached) return _cached;
  _cached = (async () => {
    try {
      const r = await fetch('/api/auth/session', { credentials: 'same-origin' });
      if (r.ok) {
        const d = await r.json();
        const a = clean(d?.ssoAuthority);
        if (a) return a;
      }
    } catch {}
    return envSsoAuthority();
  })();
  return _cached;
}
