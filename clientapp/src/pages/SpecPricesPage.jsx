import React, { useEffect, useMemo, useState } from 'react'
import { api, fmtMoney, mapAuditEntryForDrawer, MASTER_VAT_RATES, PIM_AUDIT_FIELD_LABELS } from '../api'
import { DetailDrawer, Field, Flash, Modal, Pagination, PopupPickerModal, StatusBadge } from '../components/UiKit'
import { useVinaPageExport, VinaAuditDiffDrawer } from '../vinacore-ui/index.js'

const EMPTY_SPEC_PRICE = () => ({
  id: 0,
  specCode: '',
  specName: '',
  unitCode: 'cái',
  areaCode: 'ALL',
  customerGrpCode: 'ALL',
  buyPrice: 0,
  sellPrice: 0,
  currencyCode: 'VND',
  discountVnd: 0,
  vatRateCode: 'VAT10',
  effectDTimeStart: new Date().toISOString().slice(0, 10),
  effectDTimeEnd: '2026-12-31',
  remark: '',
  flagActive: '1',
  allowBelowCostOverride: false
})

export default function SpecPricesPage() {
  const [data, setData] = useState({ items: [], count: 0, activeCount: 0 })
  const [products, setProducts] = useState([])
  const [areas, setAreas] = useState([])
  const [cgroups, setCgroups] = useState([])
  const [loading, setLoading] = useState(true)
  const [msg, setMsg] = useState(null)

  const [q, setQ] = useState('')
  const [areaCode, setAreaCode] = useState('')
  const [customerGrpCode, setCustomerGrpCode] = useState('')
  const [flagActive, setFlagActive] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)

  const [detailRow, setDetailRow] = useState(null)
  const [editing, setEditing] = useState(null)
  const [editingUnits, setEditingUnits] = useState([])
  const [pickerOpen, setPickerOpen] = useState(false)
  const [auditState, setAuditState] = useState({ open: false, title: '', subtitle: '', entries: [] })

  const openPriceAuditDiff = async (row) => {
    try {
      let r = await api.auditTrail({ entityType: 'SpecPrice', entityId: String(row.id), page: 1, pageSize: 25 })
      let itemsList = r.data?.items || []
      if (itemsList.length === 0 && row.specCode) {
        r = await api.auditTrail({ entityType: 'SpecPrice', entityId: row.specCode, page: 1, pageSize: 25 })
        itemsList = r.data?.items || []
      }
      setAuditState({
        open: true,
        title: `Audit Diff Bảng giá: ${row.specCode} (${row.unitCode})`,
        subtitle: row.specName || 'Lịch sử điều chỉnh giá quy cách',
        entries: itemsList.map(mapAuditEntryForDrawer).filter(Boolean)
      })
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const load = async () => {
    setLoading(true)
    try {
      const r = await api.specPrices({ q: q.trim(), areaCode, customerGrpCode, flagActive })
      setData(r.data || { items: [], count: 0, activeCount: 0 })
      setPage(1)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setLoading(false)
    }
  }

  useEffect(() => {
    load()
    api.products().then(r => setProducts(r.data || [])).catch(() => {})
    api.areas().then(r => setAreas(r.data || [])).catch(() => {})
    api.customerGroups().then(r => setCgroups(r.data || [])).catch(() => {})
  }, [])

  const items = data.items || []
  const paged = useMemo(() => items.slice((page - 1) * pageSize, page * pageSize), [items, page, pageSize])

  const loadUnitsForSku = async (specCode) => {
    const match = products.find(p => p.code === specCode)
    if (!match) { setEditingUnits([]); return }
    try {
      const r = await api.product(match.id)
      const base = r.data?.uom || match.uom || 'cái'
      const l2 = (r.data?.units || []).map(u => u.unitCode)
      setEditingUnits(Array.from(new Set([base, ...l2])))
    } catch {
      setEditingUnits([match.uom || 'cái'])
    }
  }

  const openEditor = async (row) => {
    const base = row ? { ...row } : EMPTY_SPEC_PRICE()
    setEditing(base)
    if (base.specCode) await loadUnitsForSku(base.specCode)
    else setEditingUnits([])
  }

  const save = async () => {
    if (!editing) return
    try {
      await api.saveSpecPrice({
        ...editing,
        buyPrice: Number(editing.buyPrice) || 0,
        sellPrice: Number(editing.sellPrice) || 0,
        discountVnd: Number(editing.discountVnd) || 0
      })
      setMsg({ ok: true, text: `Đã lưu bảng giá cho "${editing.specCode}" (${editing.unitCode})!` })
      setEditing(null)
      await load()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const remove = async (row) => {
    try {
      await api.deleteSpecPrice(row.id)
      setMsg({ ok: true, text: `Đã xóa cấu hình giá "${row.specCode}" (${row.unitCode}).` })
      if (detailRow?.id === row.id) setDetailRow(null)
      await load()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const areaLabel = (code) => {
    if (!code || code === 'ALL') return 'Toàn quốc'
    return areas.find(a => a.areaCode === code)?.areaName || code
  }

  const grpLabel = (code) => {
    if (!code || code === 'ALL') return 'Tất cả nhóm KH'
    return cgroups.find(g => g.customerGrpCode === code)?.customerGrpName || code
  }

  const netSell = (r) => Math.max(0, (Number(r.sellPrice) || 0) - (Number(r.discountVnd) || 0))

  useVinaPageExport({
    title: 'Bảng giá theo Phiên bản & Quy cách',
    onExportExcel: () => api.exportTableExcel({
      title: 'Bảng giá theo Quy cách & Phiên bản',
      fileName: 'MiniPIM-SpecPrices.xlsx',
      headers: ['Mã SKU', 'Tên hàng hóa', 'ĐVT', 'Khu vực', 'Nhóm KH', 'Giá mua', 'Giá bán', 'Chiết khấu', 'Sau CK', 'Hiệu lực'],
      rows: items.map(r => [r.specCode, r.specName || '', r.unitCode, r.areaCode || 'ALL', r.customerGrpCode || 'ALL', r.buyPrice, r.sellPrice, r.discountVnd, netSell(r), `${r.effectDTimeStart || '—'} → ${r.effectDTimeEnd || '—'}`])
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'BẢNG GIÁ QUY CÁCH',
      fileName: 'MiniPIM-SpecPrices.pdf',
      headers: ['Mã SKU', 'ĐVT', 'Khu vực', 'Nhóm KH', 'Giá mua', 'Giá bán', 'Sau CK', 'Hiệu lực'],
      rows: items.map(r => [r.specCode, r.unitCode, r.areaCode || 'ALL', r.customerGrpCode || 'ALL', fmtMoney(r.buyPrice), fmtMoney(r.sellPrice), fmtMoney(netSell(r)), `${r.effectDTimeStart || '—'} → ${r.effectDTimeEnd || '—'}`])
    })
  }, [items])

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Bảng giá theo Phiên bản &amp; Quy cách</h1>
          <div className="muted" style={{ fontSize: 12 }}>
            Thiết lập chính sách giá mua, giá bán, chiết khấu theo đơn vị tính quy đổi, khu vực và nhóm khách hàng
          </div>
        </div>
        <div className="sp" />
        <button className="btn" onClick={() => openEditor(null)}>+ Thêm chính sách giá</button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-label">Tổng cấu hình giá</div>
          <div className="kpi-val">{data.count || 0}</div>
        </div>
        <div className="kpi">
          <div className="kpi-label">Đang áp dụng</div>
          <div className="kpi-val" style={{ color: 'var(--ok)' }}>{data.activeCount || 0}</div>
        </div>
        <div className="kpi">
          <div className="kpi-label">Ngừng áp dụng</div>
          <div className="kpi-val" style={{ color: 'var(--text-muted)' }}>{Math.max(0, (data.count || 0) - (data.activeCount || 0))}</div>
        </div>
      </div>

      <div className="card">
        <div className="form-grid" style={{ marginBottom: 0 }}>
          <Field label="Tìm kiếm (SKU / Tên hàng / ĐVT)">
            <input
              value={q}
              onChange={e => setQ(e.target.value)}
              onKeyDown={e => e.key === 'Enter' && load()}
              placeholder="VD: PT-LOC-DAU, can 4L…"
            />
          </Field>
          <Field label="Khu vực áp dụng">
            <select value={areaCode} onChange={e => setAreaCode(e.target.value)}>
              <option value="">— Tất cả —</option>
              <option value="ALL">Toàn quốc (ALL)</option>
              {areas.map(a => <option key={a.areaCode} value={a.areaCode}>{a.hlevelTitle}</option>)}
            </select>
          </Field>
          <Field label="Nhóm khách hàng">
            <select value={customerGrpCode} onChange={e => setCustomerGrpCode(e.target.value)}>
              <option value="">— Tất cả —</option>
              <option value="ALL">Tất cả nhóm KH (ALL)</option>
              {cgroups.map(g => <option key={g.customerGrpCode} value={g.customerGrpCode}>{g.customerGrpName}</option>)}
            </select>
          </Field>
          <Field label="Hiệu lực">
            <select value={flagActive} onChange={e => setFlagActive(e.target.value)}>
              <option value="">— Tất cả —</option>
              <option value="1">Đang áp dụng</option>
              <option value="0">Ngừng áp dụng</option>
            </select>
          </Field>
          <div style={{ display: 'flex', alignItems: 'flex-end', gap: 6 }}>
            <button className="btn sm" onClick={load}>Tìm kiếm</button>
            <button className="btn gray sm" onClick={() => { setQ(''); setAreaCode(''); setCustomerGrpCode(''); setFlagActive('') }}>Đặt lại</button>
          </div>
        </div>
      </div>

      <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Mã hàng (SKU)</th>
                <th>Tên hàng hóa</th>
                <th>ĐVT / Quy cách</th>
                <th>Khu vực</th>
                <th>Nhóm KH</th>
                <th className="right">Giá mua</th>
                <th className="right">Giá bán</th>
                <th className="right">Chiết khấu</th>
                <th className="right">Giá sau CK</th>
                <th>VAT</th>
                <th>Hiệu lực</th>
                <th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {loading && <tr><td colSpan={12} className="muted center" style={{ padding: 24 }}>Đang tải bảng giá…</td></tr>}
              {!loading && paged.map(r => (
                <tr key={r.id} className="tr-click" onClick={() => setDetailRow(r)}>
                  <td className="mono" style={{ fontWeight: 700 }}>{r.specCode}</td>
                  <td>{r.specName || '—'}</td>
                  <td><span className="pill">{r.unitCode}</span></td>
                  <td>{areaLabel(r.areaCode)}</td>
                  <td>{grpLabel(r.customerGrpCode)}</td>
                  <td className="right tnum">{fmtMoney(r.buyPrice)}</td>
                  <td className="right tnum" style={{ fontWeight: 600 }}>{fmtMoney(r.sellPrice)}</td>
                  <td className="right tnum">{fmtMoney(r.discountVnd)}</td>
                  <td className="right tnum" style={{ fontWeight: 700, color: 'var(--brand)' }}>{fmtMoney(netSell(r))}</td>
                  <td><span className="badge info">{r.vatRateCode || 'VAT10'}</span></td>
                  <td><StatusBadge active={r.flagActive === '1'} textOn="Đang áp dụng" textOff="Ngừng" /></td>
                  <td className="right" style={{ whiteSpace: 'nowrap' }} onClick={e => e.stopPropagation()}>
                    <button type="button" className="btn ghost sm" onClick={() => openPriceAuditDiff(r)}>Xem Audit Diff</button>{' '}
                    <button className="btn ghost sm" onClick={() => openEditor(r)}>Sửa</button>{' '}
                    <button className="btn gray sm" onClick={() => remove(r)}>Xóa</button>
                  </td>
                </tr>
              ))}
              {!loading && paged.length === 0 && (
                <tr><td colSpan={12} className="muted center" style={{ padding: 24 }}>Chưa có dữ liệu bảng giá phù hợp.</td></tr>
              )}
            </tbody>
          </table>
        </div>
        <Pagination total={items.length} page={page} pageSize={pageSize} onPageChange={setPage} onPageSizeChange={s => { setPageSize(s); setPage(1) }} />
      </div>

      <DetailDrawer
        open={!!detailRow}
        title={detailRow ? `${detailRow.specCode} — ${detailRow.unitCode}` : ''}
        subtitle={detailRow?.specName || 'Chi tiết chính sách giá quy cách'}
        badges={detailRow && <StatusBadge active={detailRow.flagActive === '1'} textOn="Đang áp dụng" textOff="Ngừng áp dụng" />}
        onClose={() => setDetailRow(null)}
        footer={detailRow && (
          <>
            <button className="btn gray" onClick={() => setDetailRow(null)}>Đóng</button>
            <button type="button" className="btn ghost" onClick={() => openPriceAuditDiff(detailRow)}>Xem Audit Diff</button>
            <button className="btn danger" onClick={() => remove(detailRow)}>Xóa bảng giá</button>
            <button className="btn" onClick={() => { const cur = detailRow; setDetailRow(null); openEditor(cur) }}>Chỉnh sửa</button>
          </>
        )}
      >
        {detailRow && (
          <>
            <div className="dl">
              <div className="dl-item"><span className="k">Mã hàng (SKU)</span><span className="v mono">{detailRow.specCode}</span></div>
              <div className="dl-item"><span className="k">Đơn vị tính</span><span className="v">{detailRow.unitCode}</span></div>
              <div className="dl-item"><span className="k">Khu vực áp dụng</span><span className="v">{areaLabel(detailRow.areaCode)}</span></div>
              <div className="dl-item"><span className="k">Nhóm khách hàng</span><span className="v">{grpLabel(detailRow.customerGrpCode)}</span></div>
              <div className="dl-item"><span className="k">Giá nhập / vốn</span><span className="v tnum">{fmtMoney(detailRow.buyPrice)}</span></div>
              <div className="dl-item"><span className="k">Giá bán niêm yết</span><span className="v tnum">{fmtMoney(detailRow.sellPrice)}</span></div>
              <div className="dl-item"><span className="k">Chiết khấu mặc định</span><span className="v tnum">{fmtMoney(detailRow.discountVnd)}</span></div>
              <div className="dl-item"><span className="k">Giá bán sau CK</span><span className="v tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(netSell(detailRow))}</span></div>
              <div className="dl-item"><span className="k">Thuế suất VAT</span><span className="v">{detailRow.vatRateCode || 'VAT10'} ({detailRow.vatRate ?? 10}%)</span></div>
              <div className="dl-item"><span className="k">Hiệu lực từ ngày</span><span className="v">{detailRow.effectDTimeStart || '—'}</span></div>
              <div className="dl-item"><span className="k">Hiệu lực đến ngày</span><span className="v">{detailRow.effectDTimeEnd || '—'}</span></div>
              <div className="dl-item"><span className="k">Loại tiền tệ</span><span className="v">{detailRow.currencyCode || 'VND'}</span></div>
            </div>
            <div className="section-h">Ghi chú chính sách giá</div>
            <p className="muted" style={{ margin: 0 }}>{detailRow.remark || 'Không có ghi chú.'}</p>
          </>
        )}
      </DetailDrawer>

      {editing && (
        <Modal
          title={editing.id ? `Cập nhật bảng giá: ${editing.specCode}` : 'Thêm chính sách giá theo quy cách'}
          onClose={() => setEditing(null)}
          wide
          footer={
            <>
              <button className="btn gray" onClick={() => setEditing(null)}>Đóng</button>
              <button className="btn" onClick={save}>Lưu bảng giá</button>
            </>
          }
        >
          <div className="form-grid-2">
            <Field label="Hàng hóa (SKU) *">
              <div className="input-group">
                <input
                  value={editing.specCode}
                  onChange={e => setEditing({ ...editing, specCode: e.target.value })}
                  placeholder="Chọn hoặc nhập mã SKU…"
                />
                <button type="button" className="btn ghost sm" onClick={() => setPickerOpen(true)}>Chọn SP…</button>
              </div>
            </Field>
            <Field label="Tên hàng hóa">
              <input value={editing.specName || ''} onChange={e => setEditing({ ...editing, specName: e.target.value })} />
            </Field>
          </div>

          <div className="form-grid-3" style={{ marginTop: 10 }}>
            <Field label="Đơn vị tính *">
              {editingUnits.length > 0 ? (
                <select value={editing.unitCode} onChange={e => setEditing({ ...editing, unitCode: e.target.value })}>
                  {editingUnits.map(u => <option key={u} value={u}>{u}</option>)}
                </select>
              ) : (
                <input value={editing.unitCode} onChange={e => setEditing({ ...editing, unitCode: e.target.value })} placeholder="VD: cái, can 4L, hộp…" />
              )}
            </Field>
            <Field label="Khu vực áp dụng">
              <select value={editing.areaCode || 'ALL'} onChange={e => setEditing({ ...editing, areaCode: e.target.value })}>
                <option value="ALL">Toàn quốc (ALL)</option>
                {areas.map(a => <option key={a.areaCode} value={a.areaCode}>{a.hlevelTitle}</option>)}
              </select>
            </Field>
            <Field label="Nhóm khách hàng">
              <select value={editing.customerGrpCode || 'ALL'} onChange={e => setEditing({ ...editing, customerGrpCode: e.target.value })}>
                <option value="ALL">Tất cả nhóm KH (ALL)</option>
                {cgroups.map(g => <option key={g.customerGrpCode} value={g.customerGrpCode}>{g.customerGrpName}</option>)}
              </select>
            </Field>
          </div>

          <div className="form-grid-3" style={{ marginTop: 10 }}>
            <Field label="Giá nhập / vốn (VNĐ)"><input type="number" min="0" value={editing.buyPrice} onChange={e => setEditing({ ...editing, buyPrice: e.target.value })} /></Field>
            <Field label="Giá bán (VNĐ) *"><input type="number" min="0" value={editing.sellPrice} onChange={e => setEditing({ ...editing, sellPrice: e.target.value })} /></Field>
            <Field label="Chiết khấu mặc định (VNĐ)"><input type="number" min="0" value={editing.discountVnd} onChange={e => setEditing({ ...editing, discountVnd: e.target.value })} /></Field>
          </div>

          <div className="form-grid-4" style={{ display: 'grid', gridTemplateColumns: 'repeat(4, minmax(0, 1fr))', gap: 12, marginTop: 10 }}>
            <Field label="Thuế suất VAT">
              <select value={editing.vatRateCode || 'VAT10'} onChange={e => setEditing({ ...editing, vatRateCode: e.target.value })}>
                {MASTER_VAT_RATES.map(v => <option key={v.code} value={v.code}>{v.name}</option>)}
              </select>
            </Field>
            <Field label="Hiệu lực từ">
              <input type="date" value={editing.effectDTimeStart || ''} onChange={e => setEditing({ ...editing, effectDTimeStart: e.target.value })} />
            </Field>
            <Field label="Hiệu lực đến">
              <input type="date" value={editing.effectDTimeEnd || ''} onChange={e => setEditing({ ...editing, effectDTimeEnd: e.target.value })} />
            </Field>
            <Field label="Trạng thái">
              <select value={editing.flagActive || '1'} onChange={e => setEditing({ ...editing, flagActive: e.target.value })}>
                <option value="1">Đang áp dụng</option>
                <option value="0">Ngừng áp dụng</option>
              </select>
            </Field>
          </div>

          <div style={{ marginTop: 10 }}>
            <label className={`check-chip ${editing.allowBelowCostOverride ? 'on' : ''}`}>
              <input
                type="checkbox"
                checked={!!editing.allowBelowCostOverride}
                onChange={e => setEditing({ ...editing, allowBelowCostOverride: e.target.checked })}
              /> Phê duyệt ngoại lệ bán dưới giá vốn (Clearance / Promo)
            </label>
          </div>
          <div style={{ marginTop: 10 }}>
            <Field label="Ghi chú chính sách">
              <textarea rows={2} value={editing.remark || ''} onChange={e => setEditing({ ...editing, remark: e.target.value })} />
            </Field>
          </div>
        </Modal>
      )}

      {pickerOpen && (
        <PopupPickerModal
          title="Chọn Hàng hóa áp dụng bảng giá"
          rows={products}
          rowKey={r => r.code}
          columns={[
            { label: 'Mã SKU', key: 'code', mono: true },
            { label: 'Tên hàng hóa', key: 'name' },
            { label: 'ĐVT gốc', key: 'uom' },
            { label: 'Giá bán gốc', right: true, render: r => fmtMoney(r.salePrice) }
          ]}
          onPick={async (p) => {
            setEditing(prev => ({
              ...prev,
              specCode: p.code,
              specName: p.name,
              unitCode: p.uom || 'cái',
              buyPrice: p.costPrice || 0,
              sellPrice: p.salePrice || 0,
              vatRateCode: p.vatRateCode || 'VAT10'
            }))
            setPickerOpen(false)
            await loadUnitsForSku(p.code)
          }}
          onClose={() => setPickerOpen(false)}
        />
      )}

      <VinaAuditDiffDrawer
        open={auditState.open}
        onClose={() => setAuditState(s => ({ ...s, open: false }))}
        title={auditState.title}
        subtitle={auditState.subtitle}
        entries={auditState.entries}
        fieldLabels={PIM_AUDIT_FIELD_LABELS}
      />
    </>
  )
}
