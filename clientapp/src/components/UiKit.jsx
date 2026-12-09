import React, { useMemo, useRef, useState } from 'react'

export function Flash({ msg, onClose }) {
  if (!msg) return null
  const cls = msg.ok ? 'ok' : msg.warn ? 'warn' : 'err'
  return (
    <div className={`flash ${cls}`} style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
      <span style={{ flex: 1 }}>{msg.text}</span>
      {onClose && <button className="btn gray sm" onClick={onClose}>×</button>}
    </div>
  )
}

export function Field({ label, hint, children, span }) {
  return (
    <div className="fld" style={span ? { gridColumn: `span ${span}` } : undefined}>
      {label && <label className="fld-lbl">{label}</label>}
      {children}
      {hint && <span className="muted" style={{ fontSize: 11.5, marginTop: 2 }}>{hint}</span>}
    </div>
  )
}

export function Modal({ title, onClose, wide, xl, top, small, children, footer }) {
  const downOnBackdrop = useRef(false)
  const sizeCls = xl ? 'modal xl' : wide ? 'modal wide' : small ? 'modal sm' : 'modal'
  return (
    <div
      className={`modal-bg${top ? ' top' : ''}`}
      onMouseDown={e => { downOnBackdrop.current = e.target === e.currentTarget }}
      onClick={e => {
        if (downOnBackdrop.current && e.target === e.currentTarget) onClose()
        downOnBackdrop.current = false
      }}
    >
      <div className={sizeCls} role="dialog" aria-modal="true">
        <div className="modal-head">
          <h2>{title}</h2>
          <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
        </div>
        <div>{children}</div>
        {footer && <div className="modal-foot">{footer}</div>}
      </div>
    </div>
  )
}

export function DetailDrawer({ open, title, subtitle, badges, wide, onClose, footer, children }) {
  const downOnBackdrop = useRef(false)
  React.useEffect(() => {
    if (!open) return
    const onKey = (e) => { if (e.key === 'Escape') onClose?.() }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [open, onClose])

  if (!open) return null
  return (
    <div
      className="drawer-bg"
      onMouseDown={e => { downOnBackdrop.current = e.target === e.currentTarget }}
      onClick={e => {
        if (downOnBackdrop.current && e.target === e.currentTarget) onClose?.()
        downOnBackdrop.current = false
      }}
      role="dialog"
      aria-modal="true"
      aria-label={title || 'Chi tiết'}
    >
      <div className={`drawer${wide ? ' wide' : ''}`}>
        <div className="drawer-head">
          <div style={{ minWidth: 0, flex: 1 }}>
            <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
              <h2 className="drawer-title">{title}</h2>
              {badges}
            </div>
            {subtitle && <div className="drawer-sub">{subtitle}</div>}
          </div>
          <button type="button" className="btn gray sm" onClick={onClose} aria-label="Đóng ngăn chi tiết">Đóng</button>
        </div>
        <div className="drawer-body">{children}</div>
        {footer && <div className="drawer-foot">{footer}</div>}
      </div>
    </div>
  )
}

export function Pagination({ total, page, pageSize = 15, onPageChange, onPageSizeChange }) {
  const safeSize = [15, 25, 50].includes(Number(pageSize)) ? Number(pageSize) : 15
  const totalPages = Math.max(1, Math.ceil(total / safeSize))
  const cur = Math.min(Math.max(1, page), totalPages)
  const start = total === 0 ? 0 : (cur - 1) * safeSize + 1
  const end = Math.min(total, cur * safeSize)
  return (
    <div className="pager">
      <span className="muted">
        Trang <b>{cur}</b> / <b>{totalPages}</b> · Tổng <b>{total}</b> bản ghi ({start}–{end})
      </span>
      <div className="pager-btns">
        {onPageSizeChange && (
          <select
            aria-label="Số dòng mỗi trang"
            value={safeSize}
            onChange={e => onPageSizeChange(Number(e.target.value))}
            style={{ width: 'auto', padding: '4px 8px', fontSize: 12 }}
          >
            <option value={15}>15 dòng/trang</option>
            <option value={25}>25 dòng/trang</option>
            <option value={50}>50 dòng/trang</option>
          </select>
        )}
        <button type="button" className="btn gray sm" disabled={cur <= 1} onClick={() => onPageChange(1)}>«</button>
        <button type="button" className="btn gray sm" disabled={cur <= 1} onClick={() => onPageChange(cur - 1)}>Trước</button>
        <span className="pill">Trang {cur}/{totalPages}</span>
        <button type="button" className="btn gray sm" disabled={cur >= totalPages} onClick={() => onPageChange(cur + 1)}>Sau</button>
        <button type="button" className="btn gray sm" disabled={cur >= totalPages} onClick={() => onPageChange(totalPages)}>»</button>
      </div>
    </div>
  )
}

export function StatusBadge({ active, textOn = 'Đang hoạt động', textOff = 'Ngừng hoạt động' }) {
  const isOn = active === true || active === 1 || active === '1'
  return <span className={`badge ${isOn ? 'success' : 'dark'}`}>{isOn ? textOn : textOff}</span>
}

export function ProductStatusBadge({ status }) {
  const active = status === 0 || status === '0'
  return <span className={`badge ${active ? 'success' : 'dark'}`}>{active ? 'Đang kinh doanh' : 'Ngừng kinh doanh'}</span>
}

export function ApprovalStatusBadge({ status }) {
  const s = (status || 'Draft').toLowerCase()
  const map = {
    draft: { cls: 'secondary', label: 'Nháp (Draft)' },
    review: { cls: 'warning', label: 'Chờ duyệt (Review)' },
    published: { cls: 'success', label: 'Đã phát hành' },
    archived: { cls: 'dark', label: 'Lưu trữ' }
  }
  const m = map[s] || { cls: 'secondary', label: status || 'Draft' }
  return <span className={`badge ${m.cls}`}>{m.label}</span>
}

export function CompletenessBadge({ score }) {
  const n = Number(score ?? 0)
  const cls = n >= 85 ? 'success' : n >= 60 ? 'warning' : 'danger'
  return <span className={`badge ${cls}`}>{n}%</span>
}

export function ProductTypeBadge({ type }) {
  const t = (type || 'PRODUCT').toUpperCase()
  const map = {
    PRODUCT: { cls: 'primary', label: 'Hàng hóa' },
    SERVICE: { cls: 'info', label: 'Dịch vụ' },
    COMBO: { cls: 'warning', label: 'Combo' }
  }
  const m = map[t] || { cls: 'secondary', label: t }
  return <span className={`badge ${m.cls}`}>{m.label}</span>
}

export function OrderStatusBadge({ status }) {
  const s = (status || 'PENDING').toUpperCase()
  const map = {
    PENDING: { cls: 'warning', label: 'Chờ duyệt' },
    APPROVE: { cls: 'primary', label: 'Đã duyệt' },
    DELIVERY: { cls: 'info', label: 'Đang giao' },
    FINISH: { cls: 'success', label: 'Hoàn thành' },
    CANCEL: { cls: 'danger', label: 'Đã hủy' }
  }
  const m = map[s] || { cls: 'secondary', label: s }
  return <span className={`badge ${m.cls}`}>{m.label}</span>
}

/**
 * Reusable live Popup Picker modal (supports single "Chọn" and multi-select checkbox + "Áp dụng").
 * Always rendered inside .modal-bg.top so it cleanly overlays parent form modals.
 */
export function PopupPickerModal({
  title,
  columns,
  rows,
  loading = false,
  multi = false,
  selectedKeys = [],
  rowKey = (r) => r.code || r.id,
  searchPlaceholder = 'Tìm theo mã hoặc tên…',
  onSearch,
  onPick,
  onPickMany,
  onClose,
  emptyText = 'Không có dữ liệu phù hợp.'
}) {
  const [kw, setKw] = useState('')
  const [picked, setPicked] = useState(() => new Set(selectedKeys))

  const filtered = useMemo(() => {
    if (onSearch) return rows
    const q = kw.trim().toLowerCase()
    if (!q) return rows
    return rows.filter(r => JSON.stringify(r).toLowerCase().includes(q))
  }, [rows, kw, onSearch])

  const toggle = (k) => {
    const next = new Set(picked)
    if (next.has(k)) next.delete(k)
    else next.add(k)
    setPicked(next)
  }

  const applyMany = () => {
    const chosen = rows.filter(r => picked.has(rowKey(r)))
    onPickMany && onPickMany(chosen)
  }

  return (
    <Modal
      title={title}
      onClose={onClose}
      wide
      top
      footer={
        multi ? (
          <>
            <span className="muted" style={{ marginRight: 'auto' }}>Đã chọn {picked.size} dòng</span>
            <button type="button" className="btn gray" onClick={onClose}>Hủy</button>
            <button type="button" className="btn" onClick={applyMany}>Áp dụng</button>
          </>
        ) : (
          <button type="button" className="btn gray" onClick={onClose}>Đóng</button>
        )
      }
    >
      <div className="toolbar">
        <input
          placeholder={searchPlaceholder}
          value={kw}
          onChange={e => {
            setKw(e.target.value)
            if (onSearch) onSearch(e.target.value)
          }}
          style={{ flex: 1 }}
        />
        {onSearch && (
          <button type="button" className="btn ghost sm" onClick={() => onSearch(kw)}>Lọc</button>
        )}
      </div>

      {loading ? (
        <p className="muted" style={{ padding: 20, textAlign: 'center' }}>Đang tải dữ liệu…</p>
      ) : (
        <div className="table-wrap" style={{ maxHeight: 420, overflowY: 'auto', border: '1px solid var(--line)', borderRadius: 8 }}>
          <table>
            <thead>
              <tr>
                {multi && <th style={{ width: 38 }}></th>}
                {columns.map((c, i) => <th key={i} className={c.right ? 'right' : ''}>{c.label}</th>)}
                {!multi && <th style={{ width: 88 }} className="right">Thao tác</th>}
              </tr>
            </thead>
            <tbody>
              {filtered.map((r, idx) => {
                const k = rowKey(r)
                return (
                  <tr key={k ?? idx}>
                    {multi && (
                      <td>
                        <input
                          type="checkbox"
                          checked={picked.has(k)}
                          onChange={() => toggle(k)}
                        />
                      </td>
                    )}
                    {columns.map((c, i) => (
                      <td key={i} className={c.right ? 'right' : c.mono ? 'mono' : ''}>
                        {c.render ? c.render(r) : r[c.key]}
                      </td>
                    ))}
                    {!multi && (
                      <td className="right">
                        <button type="button" className="btn sm" onClick={() => onPick(r)}>Chọn</button>
                      </td>
                    )}
                  </tr>
                )
              })}
              {filtered.length === 0 && (
                <tr>
                  <td colSpan={columns.length + 1} className="muted center" style={{ padding: 20 }}>{emptyText}</td>
                </tr>
              )}
            </tbody>
          </table>
        </div>
      )}
    </Modal>
  )
}
