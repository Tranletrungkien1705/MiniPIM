import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { api, fmtDateTime, mapAuditEntryForDrawer, parseJsonSafe, PIM_AUDIT_FIELD_LABELS } from '../api'
import { DetailDrawer, Field, Flash, Modal, Pagination } from '../components/UiKit'
import { Icon } from '../components/EnterprisePrimitives'
import { useVinaPageExport, VinaAuditDiffDrawer } from '../vinacore-ui/index.js'

const CHANGE_BADGE = {
  changed: { cls: 'warn', text: 'Thay đổi' },
  added: { cls: 'ok', text: 'Thêm mới' },
  removed: { cls: 'err', text: 'Đã xóa' },
  unchanged: { cls: 'gray', text: 'Giữ nguyên' }
}

const ACTION_BADGE = {
  Create: 'ok',
  Update: 'info',
  Delete: 'err',
  BomUpdate: 'warn',
  Workflow: 'info',
  Rollback: 'warn'
}

const ENTITY_TYPE_LABELS = {
  Product: 'Sản phẩm (SKU)',
  BomLine: 'Định mức BOM',
  SpecPrice: 'Bảng giá quy cách',
  ProductUnit: 'ĐVT quy đổi',
  ProductVariant: 'Biến thể SKU'
}

function formatJsonPretty(rawOrObj) {
  if (!rawOrObj) return '{}'
  if (typeof rawOrObj === 'string') {
    const parsed = parseJsonSafe(rawOrObj, null)
    return parsed ? JSON.stringify(parsed, null, 2) : rawOrObj
  }
  try {
    return JSON.stringify(rawOrObj, null, 2)
  } catch (err) {
    console.warn('[MiniPIM.Audit] JSON pretty-print fallback:', err)
    return String(rawOrObj)
  }
}

/**
 * Bảng đối chiếu chênh lệch cấp trường (OldValue -> NewValue) với lọc trường thay đổi.
 */
export function FieldDiffTable({
  changes = [],
  changedOnly = true,
  onToggleChangedOnly,
  oldColumnLabel = 'Giá trị cũ (Before)',
  newColumnLabel = 'Giá trị mới (After)'
}) {
  const rows = useMemo(
    () => (changedOnly ? changes.filter(c => c.changeType !== 'unchanged') : changes),
    [changes, changedOnly]
  )
  const changedCount = useMemo(
    () => changes.filter(c => c.changeType !== 'unchanged').length,
    [changes]
  )

  return (
    <div>
      {typeof onToggleChangedOnly === 'function' && (
        <div className="toolbar" style={{ marginBottom: 10 }}>
          <label className={`check-chip ${changedOnly ? 'on' : ''}`}>
            <input
              type="checkbox"
              checked={changedOnly}
              onChange={e => onToggleChangedOnly(e.target.checked)}
            />
            Chỉ hiện trường thay đổi ({changedCount} / {changes.length})
          </label>
        </div>
      )}
      <div className="table-wrap">
        <table>
          <thead>
            <tr>
              <th>Trường dữ liệu</th>
              <th>Mã trường</th>
              <th>Loại</th>
              <th>{oldColumnLabel}</th>
              <th>{newColumnLabel}</th>
            </tr>
          </thead>
          <tbody>
            {rows.length === 0 ? (
              <tr>
                <td colSpan={5} className="muted center" style={{ padding: 20 }}>
                  Không có trường nào thay đổi giữa hai ảnh chụp dữ liệu.
                </td>
              </tr>
            ) : rows.map((c, idx) => {
              const badge = CHANGE_BADGE[c.changeType] || CHANGE_BADGE.changed
              return (
                <tr key={`${c.field}_${idx}`}>
                  <td style={{ fontWeight: 600 }}>{c.label || PIM_AUDIT_FIELD_LABELS[c.field] || c.field}</td>
                  <td className="mono muted" style={{ fontSize: 12 }}>{c.field}</td>
                  <td><span className={`badge ${badge.cls}`}>{badge.text}</span></td>
                  <td style={{ background: c.changeType === 'unchanged' ? 'transparent' : '#fef2f2', color: '#991b1b', wordBreak: 'break-word' }}>
                    {c.oldValue ?? '—'}
                  </td>
                  <td style={{ background: c.changeType === 'unchanged' ? 'transparent' : '#ecfdf5', color: '#065f46', fontWeight: 600, wordBreak: 'break-word' }}>
                    {c.newValue ?? '—'}
                  </td>
                </tr>
              )
            })}
          </tbody>
        </table>
      </div>
    </div>
  )
}

/**
 * Khung so sánh song song BeforeJson và AfterJson.
 */
export function BeforeAfterDiff({ beforeJson, afterJson, before, after }) {
  const leftText = useMemo(() => formatJsonPretty(before ?? beforeJson), [before, beforeJson])
  const rightText = useMemo(() => formatJsonPretty(after ?? afterJson), [after, afterJson])

  return (
    <div className="split-2">
      <div className="card" style={{ marginBottom: 0, borderColor: '#fecaca', background: '#fffafa', padding: 12 }}>
        <div className="toolbar" style={{ marginBottom: 8 }}>
          <span className="badge err">BeforeJson (Trước thay đổi)</span>
        </div>
        <pre className="mono" style={{ margin: 0, fontSize: 12, lineHeight: 1.5, overflowX: 'auto', maxHeight: 360, whiteSpace: 'pre-wrap', wordBreak: 'break-word' }}>
          {leftText}
        </pre>
      </div>
      <div className="card" style={{ marginBottom: 0, borderColor: '#a7f3d0', background: '#f6fef9', padding: 12 }}>
        <div className="toolbar" style={{ marginBottom: 8 }}>
          <span className="badge ok">AfterJson (Sau thay đổi)</span>
        </div>
        <pre className="mono" style={{ margin: 0, fontSize: 12, lineHeight: 1.5, overflowX: 'auto', maxHeight: 360, whiteSpace: 'pre-wrap', wordBreak: 'break-word' }}>
          {rightText}
        </pre>
      </div>
    </div>
  )
}

/**
 * Trình kiểm tra chi tiết Audit Diff (gồm FieldDiffTable + BeforeAfterDiff + hành động Dry-run & Export).
 */
export function AuditDiffViewer({
  diff,
  loading,
  onOpenDrawer,
  onOpenHistory,
  onRestorePreview,
  onExportDiffExcel,
  onExportDiffPdf
}) {
  const [viewMode, setViewMode] = useState('table') // table | json
  const [changedOnly, setChangedOnly] = useState(true)

  if (loading) {
    return (
      <div className="card" style={{ padding: 24 }}>
        <div className="muted center">Đang tải chi tiết chênh lệch trường (Audit Diff)…</div>
      </div>
    )
  }

  if (!diff) {
    return (
      <div className="card" style={{ padding: 24 }}>
        <div className="muted center">Chọn một bản ghi nhật ký kiểm toán ở danh sách phía trên để xem Field Diff &amp; Mô phỏng khôi phục.</div>
      </div>
    )
  }

  return (
    <div className="card" data-testid="audit-diff-viewer">
      <div className="toolbar" style={{ marginBottom: 12 }}>
        <div style={{ minWidth: 0, flex: '1 1 280px' }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
            <h2 style={{ margin: 0 }}>
              Chi tiết Audit #{diff.entryId} — {diff.entityCode || diff.entityId}
            </h2>
            <span className={`badge ${ACTION_BADGE[diff.action] || 'info'}`}>{diff.actionLabel || diff.action}</span>
            <span className="pill">{ENTITY_TYPE_LABELS[diff.entityType] || diff.entityType}</span>
          </div>
          <div className="muted" style={{ fontSize: 12, marginTop: 4 }}>
            Đối tượng: <b>{diff.entityName || diff.entityCode}</b> · Người thao tác: <b>{diff.actor}</b>
            {diff.actorRole ? ` (${diff.actorRole})` : ''} · Thời điểm: <b>{fmtDateTime(diff.createdAtUtc)}</b>
          </div>
        </div>
        <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
          <button type="button" className="btn ghost sm" onClick={onOpenHistory}>
            Lịch sử phiên bản
          </button>
          <button type="button" className="btn ghost sm" onClick={onOpenDrawer}>
            Xem Audit Diff (Drawer)
          </button>
          <button type="button" className="btn warning sm" onClick={onRestorePreview}>
            Mô phỏng Khôi phục (Dry-run)
          </button>
          <button type="button" className="btn ghost sm" onClick={onExportDiffExcel}>
            Xuất Diff Excel
          </button>
          <button type="button" className="btn ghost sm" onClick={onExportDiffPdf}>
            Xuất Diff PDF
          </button>
        </div>
      </div>

      <div className="tabs" role="tablist" aria-label="Chế độ xem Audit Diff">
        <button
          type="button"
          role="tab"
          aria-selected={viewMode === 'table'}
          className={`tab-btn ${viewMode === 'table' ? 'active' : ''}`}
          onClick={() => setViewMode('table')}
        >
          Bảng Field Diff ({diff.changedCount ?? 0} thay đổi)
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={viewMode === 'json'}
          className={`tab-btn ${viewMode === 'json' ? 'active' : ''}`}
          onClick={() => setViewMode('json')}
        >
          So sánh Before / After JSON
        </button>
      </div>

      {viewMode === 'table' ? (
        <FieldDiffTable
          changes={diff.changes || []}
          changedOnly={changedOnly}
          onToggleChangedOnly={setChangedOnly}
        />
      ) : (
        <BeforeAfterDiff
          beforeJson={diff.beforeJson}
          afterJson={diff.afterJson}
          before={diff.before}
          after={diff.after}
        />
      )}
    </div>
  )
}

/**
 * Ngăn kéo dòng thời gian lịch sử thay đổi của một thực thể (SKU / BOM / Bảng giá).
 */
export function VersionHistoryDrawer({
  open,
  onClose,
  entityLabel,
  entries = [],
  activeEntryId,
  onSelectEntry,
  onRestorePreview,
  onNavigateEntity
}) {
  return (
    <DetailDrawer
      open={open}
      onClose={onClose}
      title={`Lịch sử phiên bản: ${entityLabel || 'Thực thể'}`}
      subtitle={`Tổng ${entries.length} mốc kiểm toán đã ghi nhận`}
      footer={
        <>
          {onNavigateEntity && (
            <button type="button" className="btn ghost" onClick={onNavigateEntity}>
              Mở hồ sơ chi tiết →
            </button>
          )}
          <button type="button" className="btn" onClick={onClose}>Đóng</button>
        </>
      }
    >
      {entries.length === 0 ? (
        <p className="muted">Chưa có mốc lịch sử nào cho đối tượng này.</p>
      ) : (
        <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
          {entries.map((item) => {
            const isActive = item.id === activeEntryId
            return (
              <div
                key={item.id}
                className="card"
                style={{
                  marginBottom: 0,
                  padding: 12,
                  borderColor: isActive ? 'var(--brand)' : 'var(--border)',
                  background: isActive ? 'var(--brand-soft)' : '#fff'
                }}
              >
                <div className="toolbar" style={{ marginBottom: 4 }}>
                  <span className="mono" style={{ fontWeight: 700 }}>#{item.id}</span>
                  <span className={`badge ${ACTION_BADGE[item.action] || 'info'}`}>{item.actionLabel || item.action}</span>
                  <div className="sp" />
                  <span className="muted" style={{ fontSize: 11.5 }}>{fmtDateTime(item.createdAtUtc)}</span>
                </div>
                <div style={{ fontSize: 12.5, fontWeight: 600 }}>{item.summary}</div>
                <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>
                  Người thực hiện: <b>{item.actor}</b>{item.actorRole ? ` (${item.actorRole})` : ''} · {item.changedFieldCount} trường đổi
                </div>
                <div style={{ display: 'flex', gap: 6, marginTop: 8, flexWrap: 'wrap' }}>
                  <button type="button" className="btn ghost xs" onClick={() => onSelectEntry(item.id)}>
                    Xem Field Diff
                  </button>
                  <button type="button" className="btn warning xs" onClick={() => onRestorePreview(item.id)}>
                    Dry-run Khôi phục
                  </button>
                </div>
              </div>
            )
          })}
        </div>
      )}
    </DetailDrawer>
  )
}

export default function AuditInspectorPage() {
  const navigate = useNavigate()
  const [searchParams, setSearchParams] = useSearchParams()

  const [entityType, setEntityType] = useState(() => searchParams.get('entityType') || '')
  const [entityId, setEntityId] = useState(() => searchParams.get('entityId') || '')
  const [actor, setActor] = useState(() => searchParams.get('actor') || '')
  const [from, setFrom] = useState(() => searchParams.get('from') || '')
  const [q, setQ] = useState(() => searchParams.get('q') || '')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)

  const [loading, setLoading] = useState(true)
  const [result, setResult] = useState({ items: [], total: 0, page: 1, pageSize: 15, totalPages: 1, entityTypes: [], summary: {} })
  const [msg, setMsg] = useState(null)

  const [selectedDiff, setSelectedDiff] = useState(null)
  const [diffLoading, setDiffLoading] = useState(false)

  const [drawerOpen, setDrawerOpen] = useState(false)
  const [drawerEntries, setDrawerEntries] = useState([])

  const [historyOpen, setHistoryOpen] = useState(false)
  const [historyEntries, setHistoryEntries] = useState([])

  const [restorePreview, setRestorePreview] = useState(null)
  const [restoreBusy, setRestoreBusy] = useState(false)

  const loadList = useCallback(async (targetPage = page, targetSize = pageSize, overrides = null) => {
    setLoading(true)
    try {
      const f = overrides || { entityType, entityId, actor, from, q }
      const r = await api.auditTrail({
        entityType: f.entityType,
        entityId: f.entityId,
        actor: f.actor,
        from: f.from,
        q: f.q,
        page: targetPage,
        pageSize: targetSize
      })
      const d = r.data || { items: [], total: 0, page: 1, pageSize: targetSize, totalPages: 1, entityTypes: [], summary: {} }
      setResult(d)
      return d
    } catch (e) {
      setMsg({ ok: false, text: e.message })
      return null
    } finally {
      setLoading(false)
    }
  }, [entityType, entityId, actor, from, q, page, pageSize])

  const loadDiff = useCallback(async (entryId) => {
    if (!entryId) return
    setDiffLoading(true)
    try {
      const r = await api.auditDiff(entryId)
      setSelectedDiff(r.data || null)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setDiffLoading(false)
    }
  }, [])

  useEffect(() => {
    loadList(1, pageSize).then((d) => {
      if (d?.items?.length > 0 && !selectedDiff) {
        loadDiff(d.items[0].id)
      }
    })
  }, [])

  const applySearch = async () => {
    const nextParams = {}
    if (entityType) nextParams.entityType = entityType
    if (entityId.trim()) nextParams.entityId = entityId.trim()
    if (actor.trim()) nextParams.actor = actor.trim()
    if (from) nextParams.from = from
    if (q.trim()) nextParams.q = q.trim()
    setSearchParams(nextParams, { replace: true })
    setPage(1)
    const d = await loadList(1, pageSize)
    if (d?.items?.length > 0) loadDiff(d.items[0].id)
    else setSelectedDiff(null)
  }

  const resetFilters = async () => {
    const empty = { entityType: '', entityId: '', actor: '', from: '', q: '' }
    setEntityType('')
    setEntityId('')
    setActor('')
    setFrom('')
    setQ('')
    setSearchParams({}, { replace: true })
    setPage(1)
    const d = await loadList(1, pageSize, empty)
    if (d?.items?.length > 0) loadDiff(d.items[0].id)
  }

  const openEntityDrawer = async (entry) => {
    try {
      const r = await api.auditTrail({
        entityType: entry.entityType,
        entityId: entry.entityCode || entry.entityId,
        page: 1,
        pageSize: 30
      })
      const list = (r.data?.items || []).map(mapAuditEntryForDrawer).filter(Boolean)
      setDrawerEntries(list.length > 0 ? list : [mapAuditEntryForDrawer(entry)].filter(Boolean))
      setDrawerOpen(true)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const openVersionHistory = async (diff) => {
    if (!diff) return
    try {
      const r = await api.auditTrail({
        entityType: diff.entityType,
        entityId: diff.entityCode || diff.entityId,
        page: 1,
        pageSize: 40
      })
      setHistoryEntries(r.data?.items || [])
      setHistoryOpen(true)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const runRestorePreview = async (entryId) => {
    setRestoreBusy(true)
    try {
      const r = await api.auditRestorePreview(entryId)
      setRestorePreview(r.data || null)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setRestoreBusy(false)
    }
  }

  const confirmRestore = async () => {
    if (!restorePreview) return
    setRestoreBusy(true)
    try {
      const r = await api.auditRestoreApply(restorePreview.entryId)
      setMsg({ ok: true, text: r.data?.message || 'Đã khôi phục dữ liệu thành công!' })
      setRestorePreview(null)
      const d = await loadList(1, pageSize)
      if (d?.items?.length > 0) await loadDiff(d.items[0].id)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setRestoreBusy(false)
    }
  }

  const exportDiff = (format) => {
    if (!selectedDiff) return
    const changed = (selectedDiff.changes || []).filter(c => c.changeType !== 'unchanged')
    const rows = (changed.length > 0 ? changed : selectedDiff.changes || []).map(c => [
      c.label || c.field,
      c.field,
      CHANGE_BADGE[c.changeType]?.text || c.changeType,
      c.oldValue ?? '—',
      c.newValue ?? '—'
    ])
    const payload = {
      title: `Audit Field Diff #${selectedDiff.entryId} — ${selectedDiff.entityCode || selectedDiff.entityId}`,
      subtitle: `${selectedDiff.actionLabel} · ${selectedDiff.actor} · ${fmtDateTime(selectedDiff.createdAtUtc)}`,
      fileName: `MiniPIM-AuditDiff-${selectedDiff.entryId}.${format}`,
      headers: ['Tên trường', 'Mã trường', 'Trạng thái', 'Giá trị cũ', 'Giá trị mới'],
      rows: rows.length > 0 ? rows : [['—', '—', 'Không đổi', '—', '—']]
    }
    const call = format === 'xlsx' ? api.exportTableExcel(payload) : api.exportTablePdf(payload)
    call.catch(e => setMsg({ ok: false, text: e.message }))
  }

  const items = result.items || []
  const summary = result.summary || {}

  useVinaPageExport({
    title: 'Nhật ký Kiểm toán & So sánh Trường',
    onExportExcel: () => api.exportTableExcel({
      title: 'Nhật ký Kiểm toán Thay đổi Dữ liệu PIM',
      subtitle: `Tổng bản ghi khớp bộ lọc: ${result.total || items.length}`,
      fileName: 'MiniPIM-AuditTrail.xlsx',
      headers: ['ID', 'Thời điểm UTC', 'Loại thực thể', 'Mã / ID', 'Hành động', 'Người thao tác', 'Vai trò', 'Số trường đổi', 'Tóm tắt'],
      rows: items.map(x => [
        x.id, fmtDateTime(x.createdAtUtc), x.entityType, x.entityCode || x.entityId,
        x.actionLabel || x.action, x.actor, x.actorRole || '—', x.changedFieldCount, x.summary
      ])
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'NHẬT KÝ KIỂM TOÁN & FIELD DIFF — MINIPIM',
      subtitle: `Trang ${result.page || 1}/${result.totalPages || 1} · Tổng ${result.total || 0} bản ghi`,
      fileName: 'MiniPIM-AuditTrail.pdf',
      headers: ['ID', 'Thời điểm', 'Loại', 'Mã SKU', 'Hành động', 'Người sửa', 'Đổi', 'Tóm tắt'],
      rows: items.map(x => [
        String(x.id), fmtDateTime(x.createdAtUtc), x.entityType, x.entityCode || x.entityId,
        x.actionLabel || x.action, x.actor, String(x.changedFieldCount), x.summary
      ])
    })
  }, [items, result])

  return (
    <div data-testid="audit-inspector-page">
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Nhật ký Kiểm toán &amp; So sánh Trường</h1>
          <div className="muted" style={{ fontSize: 12 }}>
            Truy vết pháp chứng mọi thay đổi SKU, Định mức BOM, Bảng giá quy cách — Before/After Field Diff &amp; Dry-Run Restore Preview
          </div>
        </div>
        <div className="sp" />
        <button type="button" className="btn ghost sm" onClick={() => loadList(page, pageSize)}>
          <Icon name="refresh" size={14} /> Làm mới
        </button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-label">Tổng sự kiện kiểm toán</div>
          <div className="kpi-val tnum">{summary.totalEvents ?? result.total ?? 0}</div>
        </div>
        <div className="kpi">
          <div className="kpi-label">Thay đổi Sản phẩm (SKU)</div>
          <div className="kpi-val tnum" style={{ color: 'var(--brand)' }}>{summary.productEvents ?? 0}</div>
        </div>
        <div className="kpi">
          <div className="kpi-label">Thay đổi Định mức BOM</div>
          <div className="kpi-val tnum" style={{ color: 'var(--warn)' }}>{summary.bomEvents ?? 0}</div>
        </div>
        <div className="kpi">
          <div className="kpi-label">Thay đổi Bảng giá quy cách</div>
          <div className="kpi-val tnum" style={{ color: 'var(--info)' }}>{summary.priceEvents ?? 0}</div>
        </div>
      </div>

      <div className="card">
        <div className="form-grid" style={{ marginBottom: 10 }}>
          <Field label="Loại thực thể (EntityType)">
            <select value={entityType} onChange={e => setEntityType(e.target.value)}>
              <option value="">— Tất cả —</option>
              <option value="Product">Sản phẩm (Product)</option>
              <option value="BomLine">Định mức BOM (BomLine)</option>
              <option value="SpecPrice">Bảng giá quy cách (SpecPrice)</option>
              <option value="ProductVariant">Biến thể SKU (ProductVariant)</option>
              <option value="ProductUnit">ĐVT quy đổi (ProductUnit)</option>
            </select>
          </Field>
          <Field label="Mã SKU / EntityId">
            <input
              value={entityId}
              onChange={e => setEntityId(e.target.value)}
              onKeyDown={e => e.key === 'Enter' && applySearch()}
              placeholder="VD: PT-LOC-DAU, COMBO-BD1, 1…"
            />
          </Field>
          <Field label="Người thao tác (Actor)">
            <input
              value={actor}
              onChange={e => setActor(e.target.value)}
              onKeyDown={e => e.key === 'Enter' && applySearch()}
              placeholder="VD: tran.thi.bich, pricing.lead…"
            />
          </Field>
          <Field label="Từ ngày (From)">
            <input type="date" value={from} onChange={e => setFrom(e.target.value)} />
          </Field>
          <Field label="Từ khóa nội dung Diff">
            <input
              value={q}
              onChange={e => setQ(e.target.value)}
              onKeyDown={e => e.key === 'Enter' && applySearch()}
              placeholder="Tìm tên trường, giá trị cũ/mới…"
            />
          </Field>
        </div>
        <div className="toolbar" style={{ marginBottom: 0 }}>
          <div className="sp" />
          <button type="button" className="btn ghost sm" onClick={resetFilters}>Đặt lại</button>
          <button type="button" className="btn sm" onClick={applySearch}>Tìm kiếm kiểm toán</button>
        </div>
      </div>

      <div className="card" style={{ padding: 0, overflow: 'hidden' }} data-no-row-detail="true">
        <div className="table-wrap">
          <table data-no-row-detail="true">
            <thead>
              <tr>
                <th>#ID</th>
                <th>Thời điểm</th>
                <th>Thực thể</th>
                <th>Mã / Đối tượng</th>
                <th>Hành động</th>
                <th>Người thao tác</th>
                <th className="right">Trường đổi</th>
                <th>Tóm tắt thay đổi</th>
                <th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {loading && (
                <tr><td colSpan={9} className="muted center" style={{ padding: 24 }}>Đang tải nhật ký kiểm toán…</td></tr>
              )}
              {!loading && items.map(item => {
                const isSel = selectedDiff?.entryId === item.id
                return (
                  <tr
                    key={item.id}
                    className="tr-click"
                    style={isSel ? { background: 'var(--brand-soft)' } : undefined}
                    onClick={() => loadDiff(item.id)}
                  >
                    <td className="mono" style={{ fontWeight: 700 }}>#{item.id}</td>
                    <td className="muted" style={{ fontSize: 12, whiteSpace: 'nowrap' }}>{fmtDateTime(item.createdAtUtc)}</td>
                    <td><span className="pill">{ENTITY_TYPE_LABELS[item.entityType] || item.entityType}</span></td>
                    <td>
                      <div className="mono" style={{ fontWeight: 700 }}>{item.entityCode || item.entityId}</div>
                      <div className="muted" style={{ fontSize: 11.5 }}>{item.entityName}</div>
                    </td>
                    <td><span className={`badge ${ACTION_BADGE[item.action] || 'info'}`}>{item.actionLabel || item.action}</span></td>
                    <td>
                      <div style={{ fontWeight: 600 }}>{item.actor}</div>
                      {item.actorRole && <div className="muted" style={{ fontSize: 11 }}>{item.actorRole}</div>}
                    </td>
                    <td className="right tnum" style={{ fontWeight: 700 }}>{item.changedFieldCount}</td>
                    <td style={{ maxWidth: 260 }}>{item.summary}</td>
                    <td className="right" style={{ whiteSpace: 'nowrap' }} onClick={e => e.stopPropagation()}>
                      <button type="button" className="btn ghost xs" onClick={() => openEntityDrawer(item)}>
                        Xem Audit Diff
                      </button>{' '}
                      <button type="button" className="btn warning xs" onClick={() => runRestorePreview(item.id)} disabled={restoreBusy}>
                        Dry-run
                      </button>
                    </td>
                  </tr>
                )
              })}
              {!loading && items.length === 0 && (
                <tr><td colSpan={9} className="muted center" style={{ padding: 24 }}>Không có bản ghi kiểm toán nào khớp điều kiện lọc.</td></tr>
              )}
            </tbody>
          </table>
        </div>
        <Pagination
          total={result.total || 0}
          page={page}
          pageSize={pageSize}
          onPageChange={(nextPage) => { setPage(nextPage); loadList(nextPage, pageSize) }}
          onPageSizeChange={(nextSize) => { setPageSize(nextSize); setPage(1); loadList(1, nextSize) }}
        />
      </div>

      <AuditDiffViewer
        diff={selectedDiff}
        loading={diffLoading}
        onOpenDrawer={() => selectedDiff && openEntityDrawer({ id: selectedDiff.entryId, entityType: selectedDiff.entityType, entityId: selectedDiff.entityId, entityCode: selectedDiff.entityCode })}
        onOpenHistory={() => openVersionHistory(selectedDiff)}
        onRestorePreview={() => selectedDiff && runRestorePreview(selectedDiff.entryId)}
        onExportDiffExcel={() => exportDiff('xlsx')}
        onExportDiffPdf={() => exportDiff('pdf')}
      />

      <VersionHistoryDrawer
        open={historyOpen}
        onClose={() => setHistoryOpen(false)}
        entityLabel={selectedDiff ? `${selectedDiff.entityCode || selectedDiff.entityId} (${selectedDiff.entityType})` : ''}
        entries={historyEntries}
        activeEntryId={selectedDiff?.entryId}
        onSelectEntry={(id) => { loadDiff(id); setHistoryOpen(false) }}
        onRestorePreview={(id) => { setHistoryOpen(false); runRestorePreview(id) }}
        onNavigateEntity={
          selectedDiff?.entityType === 'Product' && Number(selectedDiff.entityId) > 0
            ? () => navigate(`/products/${selectedDiff.entityId}`)
            : null
        }
      />

      <VinaAuditDiffDrawer
        open={drawerOpen}
        onClose={() => setDrawerOpen(false)}
        title={selectedDiff ? `Audit Diff: ${selectedDiff.entityCode || selectedDiff.entityId}` : 'Nhật ký thay đổi'}
        subtitle={selectedDiff?.entityName || 'Đối chiếu chênh lệch cấp trường'}
        entries={drawerEntries}
        fieldLabels={PIM_AUDIT_FIELD_LABELS}
      />

      {restorePreview && (
        <Modal
          title={`Mô phỏng Khôi phục (Dry-Run) — Audit #${restorePreview.entryId}`}
          wide
          onClose={() => setRestorePreview(null)}
          footer={
            <>
              <button type="button" className="btn gray" onClick={() => setRestorePreview(null)}>Đóng</button>
              {restorePreview.canRestore && !restorePreview.isNoOp && (
                <button type="button" className="btn warning" disabled={restoreBusy} onClick={confirmRestore}>
                  {restoreBusy ? 'Đang khôi phục…' : 'Xác nhận Khôi phục thật'}
                </button>
              )}
            </>
          }
        >
          <div className="flash ok" style={{ marginBottom: 12 }}>
            <b>Chế độ Mô phỏng (Dry-Run):</b> Dữ liệu trong DB chưa thay đổi. Dưới đây là chênh lệch nếu hoàn nguyên{' '}
            <b>{restorePreview.entityCode || restorePreview.entityId}</b> về trạng thái trước nhật ký #{restorePreview.entryId}.
          </div>

          {restorePreview.warning && (
            <div className="flash err" style={{ marginBottom: 12 }}>
              {restorePreview.warning}
            </div>
          )}

          {!restorePreview.canRestore ? (
            <div className="card" style={{ background: '#fef2f2', borderColor: '#fecaca', marginBottom: 12 }}>
              <b>Không thể áp dụng khôi phục:</b> {restorePreview.blockedReason || restorePreview.summary}
            </div>
          ) : (
            <div style={{ marginBottom: 12, fontSize: 13 }}>
              <b>Tóm tắt:</b> {restorePreview.summary}
            </div>
          )}

          <FieldDiffTable
            changes={restorePreview.changes || []}
            changedOnly={true}
            oldColumnLabel="Hiện tại trong DB"
            newColumnLabel="Sau khi khôi phục"
          />
        </Modal>
      )}
    </div>
  )
}
