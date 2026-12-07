(function () {
  function apiKey() {
    try { return localStorage.getItem('minipim_api_key') || ''; } catch { return ''; }
  }

  async function apiFetch(url, opts = {}) {
    const headers = { ...(opts.headers || {}) };
    if (opts.body !== undefined && !(opts.body instanceof FormData)) {
      headers['Content-Type'] = 'application/json';
    }
    const k = apiKey();
    if (k) headers['X-Api-Key'] = k;
    const res = await fetch(url, {
      credentials: 'same-origin',
      ...opts,
      headers,
      body: opts.body !== undefined && !(opts.body instanceof FormData) ? JSON.stringify(opts.body) : opts.body
    });
    const text = await res.text();
    let data = null;
    try { data = text ? JSON.parse(text) : null; } catch { data = text; }
    if (!res.ok) {
      throw new Error(data?.error || data?.message || `HTTP ${res.status}`);
    }
    return data;
  }

  async function exportTable(format, payload) {
    const url = format === 'xlsx' ? '/api/v1/export/table.xlsx' : '/api/v1/export/table.pdf';
    const headers = { 'Content-Type': 'application/json' };
    const k = apiKey();
    if (k) headers['X-Api-Key'] = k;
    const res = await fetch(url, { method: 'POST', credentials: 'same-origin', headers, body: JSON.stringify(payload) });
    if (!res.ok) throw new Error(`Xuất ${format.toUpperCase()} thất bại (${res.status})`);
    const blob = await res.blob();
    const objUrl = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = objUrl;
    a.download = `${payload.fileName || 'minipim-export'}.${format}`;
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(objUrl), 1500);
  }

  function showFlash(ok, text) {
    const el = document.getElementById('flash');
    if (!el) return;
    el.className = `flash show ${ok ? 'ok' : 'err'}`;
    el.innerHTML = `<span>${esc(text)}</span><button class="btn gray sm" onclick="this.parentElement.className='flash'">×</button>`;
  }

  function esc(v) {
    return String(v ?? '').replace(/[&<>"']/g, s => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[s]));
  }

  function fmtMoney(n) {
    return Number(n ?? 0).toLocaleString('vi-VN') + ' ₫';
  }

  function mountSimpleMaster(cfg) {
    let rows = [];
    let page = 1;
    const pageSize = 10;
    let editingKey = null;

    const root = document.getElementById('app');
    root.innerHTML = `
      <div class="header-row">
        <div>
          <h1>${esc(cfg.title)}</h1>
          <div class="subtitle">${esc(cfg.subtitle)}</div>
        </div>
        <div class="toolbar">
          <button class="btn ghost sm" id="btnXlsx">Xuất Excel (.xlsx)</button>
          <button class="btn ghost sm" id="btnPdf">In / Tải PDF</button>
          <button class="btn" id="btnAdd">+ Thêm mới</button>
        </div>
      </div>
      <div id="flash" class="flash"></div>
      <div class="card">
        <div class="toolbar">
          <input id="qInput" style="flex:1;min-width:220px" placeholder="Tìm theo mã, tên, mô tả..." />
          <select id="flagFilter">
            <option value="">— Tất cả trạng thái —</option>
            <option value="1">Đang hoạt động</option>
            <option value="0">Ngừng hoạt động</option>
          </select>
          <button class="btn sm" id="btnSearch">Tìm kiếm</button>
        </div>
      </div>
      <div class="card" style="padding:0;overflow:hidden">
        <div class="table-wrap">
          <table>
            <thead><tr>${cfg.columns.map(c => `<th>${esc(c.label)}</th>`).join('')}<th class="right">Thao tác</th></tr></thead>
            <tbody id="tbody"></tbody>
          </table>
        </div>
        <div class="pager" id="pager"></div>
      </div>
      <div class="modal-bg" id="modalBg">
        <div class="modal">
          <div class="modal-head">
            <h2 id="modalTitle">Cập nhật</h2>
            <button class="btn gray sm" id="btnCloseModal">Đóng</button>
          </div>
          <div class="grid-2" id="modalFields"></div>
          <div class="modal-foot">
            <button class="btn gray" id="btnCancelModal">Hủy</button>
            <button class="btn" id="btnSaveModal">Lưu dữ liệu</button>
          </div>
        </div>
      </div>
    `;

    const lookups = {};

    async function load() {
      try {
        if (cfg.lookups) {
          for (const [lk, url] of Object.entries(cfg.lookups)) {
            const d = await apiFetch(url);
            lookups[lk] = Array.isArray(d) ? d : (d.items || []);
          }
        }
        const q = document.getElementById('qInput').value.trim();
        const flagActive = document.getElementById('flagFilter').value;
        const sp = new URLSearchParams();
        if (q) sp.set('q', q);
        if (flagActive) sp.set('flagActive', flagActive);
        sp.set('page', String(page));
        sp.set('pageSize', String(pageSize));
        const res = await apiFetch(`/api/v1/masters/${cfg.entity}?${sp.toString()}`);
        rows = res.items || [];
        renderTable(res.total || rows.length, res.totalPages || 1);
      } catch (e) {
        showFlash(false, e.message);
      }
    }

    function renderTable(total, totalPages) {
      const tbody = document.getElementById('tbody');
      if (!rows.length) {
        tbody.innerHTML = `<tr><td colspan="${cfg.columns.length + 1}" class="center" style="padding:20px;color:#64748b">Không có dữ liệu.</td></tr>`;
      } else {
        tbody.innerHTML = rows.map(r => `
          <tr>
            ${cfg.columns.map(c => {
              const v = c.render ? c.render(r, lookups) : esc(r[c.key] ?? '—');
              return `<td class="${c.mono ? 'mono' : ''}">${v}</td>`;
            }).join('')}
            <td class="right">
              <button class="btn ghost sm" data-edit="${esc(r[cfg.keyField])}">Sửa</button>
              <button class="btn gray sm" data-del="${esc(r[cfg.keyField])}">Xóa</button>
            </td>
          </tr>
        `).join('');
      }

      tbody.querySelectorAll('[data-edit]').forEach(b => b.onclick = () => openModal(b.dataset.edit));
      tbody.querySelectorAll('[data-del]').forEach(b => b.onclick = () => removeRow(b.dataset.del));

      const start = total === 0 ? 0 : (page - 1) * pageSize + 1;
      const end = Math.min(total, page * pageSize);
      document.getElementById('pager').innerHTML = `
        <span>Hiển thị ${start}–${end} / ${total} bản ghi</span>
        <div class="toolbar">
          <button class="btn gray sm" ${page <= 1 ? 'disabled' : ''} id="pgPrev">Trước</button>
          <span>Trang ${page}/${totalPages}</span>
          <button class="btn gray sm" ${page >= totalPages ? 'disabled' : ''} id="pgNext">Sau</button>
        </div>
      `;
      document.getElementById('pgPrev').onclick = () => { if (page > 1) { page--; load(); } };
      document.getElementById('pgNext').onclick = () => { if (page < totalPages) { page++; load(); } };
    }

    function openModal(key) {
      editingKey = key;
      const item = key ? rows.find(x => String(x[cfg.keyField]) === String(key)) : {};
      document.getElementById('modalTitle').textContent = key ? `Cập nhật ${cfg.shortName}: ${key}` : `Thêm mới ${cfg.shortName}`;
      const box = document.getElementById('modalFields');
      box.innerHTML = cfg.formFields.map(f => {
        const val = item?.[f.key] ?? f.default ?? '';
        const disabled = key && f.lockOnEdit ? 'disabled' : '';
        if (f.type === 'select') {
          const opts = typeof f.options === 'function' ? f.options(lookups, rows) : f.options;
          return `<div class="fld"><label>${esc(f.label)}</label><select id="f_${f.key}" ${disabled}>${opts.map(o => `<option value="${esc(o.value)}" ${String(o.value) === String(val) ? 'selected' : ''}>${esc(o.label)}</option>`).join('')}</select></div>`;
        }
        return `<div class="fld"><label>${esc(f.label)}</label><input id="f_${f.key}" value="${esc(val)}" ${disabled} /></div>`;
      }).join('');
      document.getElementById('modalBg').classList.add('open');
    }

    async function saveModal() {
      const payload = {};
      cfg.formFields.forEach(f => {
        payload[f.key] = document.getElementById(`f_${f.key}`).value;
      });
      try {
        if (editingKey) {
          await apiFetch(`/api/v1/masters/${cfg.entity}/${encodeURIComponent(editingKey)}`, { method: 'PUT', body: payload });
          showFlash(true, `Đã cập nhật "${editingKey}" thành công!`);
        } else {
          await apiFetch(`/api/v1/masters/${cfg.entity}`, { method: 'POST', body: payload });
          showFlash(true, 'Đã tạo mới thành công!');
        }
        document.getElementById('modalBg').classList.remove('open');
        load();
      } catch (e) {
        showFlash(false, e.message);
      }
    }

    async function removeRow(key) {
      try {
        await apiFetch(`/api/v1/masters/${cfg.entity}/${encodeURIComponent(key)}`, { method: 'DELETE' });
        showFlash(true, `Đã xóa "${key}"!`);
        load();
      } catch (e) {
        showFlash(false, e.message);
      }
    }

    async function runExport(fmt) {
      try {
        const q = document.getElementById('qInput').value.trim();
        const flagActive = document.getElementById('flagFilter').value;
        const sp = new URLSearchParams({ page: '1', pageSize: '200' });
        if (q) sp.set('q', q);
        if (flagActive) sp.set('flagActive', flagActive);
        const res = await apiFetch(`/api/v1/masters/${cfg.entity}?${sp.toString()}`);
        const list = res.items || [];
        await exportTable(fmt, {
          title: cfg.title,
          subtitle: `Tổng số: ${list.length} bản ghi`,
          fileName: `MiniPIM-${cfg.entity}`,
          headers: cfg.columns.map(c => c.label),
          rows: list.map(r => cfg.columns.map(c => c.exportVal ? c.exportVal(r) : (r[c.key] ?? '')))
        });
      } catch (e) {
        showFlash(false, e.message);
      }
    }

    document.getElementById('btnSearch').onclick = () => { page = 1; load(); };
    document.getElementById('qInput').onkeydown = (e) => { if (e.key === 'Enter') { page = 1; load(); } };
    document.getElementById('flagFilter').onchange = () => { page = 1; load(); };
    document.getElementById('btnAdd').onclick = () => openModal(null);
    document.getElementById('btnCloseModal').onclick = () => document.getElementById('modalBg').classList.remove('open');
    document.getElementById('btnCancelModal').onclick = () => document.getElementById('modalBg').classList.remove('open');
    document.getElementById('btnSaveModal').onclick = saveModal;
    document.getElementById('btnXlsx').onclick = () => runExport('xlsx');
    document.getElementById('btnPdf').onclick = () => runExport('pdf');

    load();
  }

  window.MiniPimScreen = { apiFetch, exportTable, showFlash, esc, fmtMoney, mountSimpleMaster };
})();
