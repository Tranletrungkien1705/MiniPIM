import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { api, fmtMoney } from '../api'
import { Field, Flash, OrderStatusBadge, PopupPickerModal } from '../components/UiKit'
import { WorkflowStepper } from '../components/EnterprisePrimitives'
import { useVinaPageExport } from '../vinacore-ui/index.js'

const PO_STEPS = ['Chờ duyệt', 'Đã duyệt', 'Đang giao', 'Hoàn thành']
const STATUS_TO_STEP = { PENDING: 0, APPROVE: 1, DELIVERY: 2, FINISH: 3, CANCEL: 0 }

function computeLine(line) {
  const qty = Math.max(0, Number(line.qty) || 0)
  const unitPrice = Math.max(0, Number(line.unitPrice) || 0)
  const gross = Math.round(qty * unitPrice)
  const discountAmount = Math.min(gross, Math.max(0, Number(line.discountAmount) || 0))
  const lineSubtotal = gross - discountAmount
  const vatRate = Math.max(0, Number(line.vatRate ?? 10) || 0)
  const vatAmount = Math.round(lineSubtotal * (vatRate / 100))
  const lineTotal = lineSubtotal + vatAmount
  return { ...line, qty, unitPrice, discountAmount, vatRate, vatAmount, lineSubtotal, lineTotal }
}

const EMPTY_PO = () => ({
  id: 0,
  orderPoNo: `PO-${new Date().toISOString().slice(0, 7).replace('-', '')}-${String(Math.floor(100 + Math.random() * 900))}`,
  areaCode: '',
  areaName: '',
  dealerCode: '',
  dealerSubName: '',
  customerCode: '',
  customerGrpCode: 'DAILY',
  headerDiscountAmount: 0,
  totalValPaid: 0,
  ordStatus: 'PENDING',
  orderDate: new Date().toISOString().slice(0, 10),
  remark: '',
  items: []
})

export default function OrderPoDetailPage() {
  const { id: rawId } = useParams()
  const navigate = useNavigate()
  const isNew = !rawId || rawId === 'new' || rawId === '0'
  const numericId = isNew ? 0 : Number(rawId)

  const [tab, setTab] = useState('general') // general | lines | workflow
  const [po, setPo] = useState(() => EMPTY_PO())
  const [areas, setAreas] = useState([])
  const [customers, setCustomers] = useState([])
  const [products, setProducts] = useState([])
  const [productUnitsMap, setProductUnitsMap] = useState({})
  const [picker, setPicker] = useState(null) // 'dealer' | 'area' | 'product_multi' | { lineIdx }
  const [loading, setLoading] = useState(!isNew)
  const [saving, setSaving] = useState(false)
  const [msg, setMsg] = useState(null)

  const loadLookups = useCallback(async () => {
    const [aRes, cRes, pRes] = await Promise.all([
      api.areas().catch(() => ({ data: [] })),
      api.customers().catch(() => ({ data: [] })),
      api.products().catch(() => ({ data: [] }))
    ])
    const custList = cRes.data || []
    setAreas(aRes.data || [])
    setCustomers(custList)
    setProducts(pRes.data || [])
    return custList
  }, [])

  const loadPo = useCallback(async (targetId, custList = []) => {
    if (!targetId) {
      setPo(EMPTY_PO())
      setLoading(false)
      return
    }
    setLoading(true)
    try {
      const r = await api.orderPo(targetId)
      const full = r.data
      if (!full) throw new Error('Không tìm thấy đơn đặt hàng PO.')
      const cust = custList.find(c => c.customerCode === (full.dealerCode || full.customerCode))
      const rawLines = (full.items && full.items.length > 0)
        ? full.items.map(it => computeLine({
            productCode: it.productCode || '',
            productName: it.productName || '',
            unitCode: it.unitCode || 'cái',
            qty: it.qty ?? 1,
            unitPrice: it.unitPrice ?? 0,
            discountAmount: it.discountAmount ?? 0,
            vatRate: it.vatRate ?? 10,
            remark: it.remark || ''
          }))
        : (full.productCode ? [computeLine({
            productCode: full.productCode,
            productName: full.productName || full.productCode,
            unitCode: 'cái',
            qty: 1,
            unitPrice: Number(full.totalValOrdActual) || 0,
            discountAmount: Number(full.totalValDiscountActual) || 0,
            vatRate: 0,
            remark: ''
          })] : [])

      const lineDiscSum = rawLines.reduce((s, l) => s + (Number(l.discountAmount) || 0), 0)
      const headerExtraDisc = Math.max(0, (Number(full.totalValDiscountActual) || 0) - lineDiscSum)
      setPo({
        ...full,
        customerGrpCode: cust?.customerGrpCode || 'DAILY',
        headerDiscountAmount: headerExtraDisc,
        items: rawLines
      })
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => {
    let active = true
    loadLookups().then(custList => {
      if (active) loadPo(isNew ? 0 : numericId, custList)
    })
    return () => { active = false }
  }, [isNew, numericId, loadLookups, loadPo])

  const ensureUnitsForProduct = async (prod) => {
    if (!prod || productUnitsMap[prod.code]) return productUnitsMap[prod.code] || [prod.uom || 'cái']
    try {
      const r = await api.product(prod.id)
      const list = Array.from(new Set([r.data?.uom || prod.uom || 'cái', ...(r.data?.units || []).map(u => u.unitCode)]))
      setProductUnitsMap(prev => ({ ...prev, [prod.code]: list }))
      return list
    } catch {
      return [prod.uom || 'cái']
    }
  }

  const resolveLinePricing = async (lineIdx, specCode, unitCode, targetArea, targetGrp) => {
    try {
      const r = await api.resolveSpecPrice({
        specCode,
        unitCode: unitCode || '',
        areaCode: targetArea || 'ALL',
        customerGrpCode: targetGrp || 'ALL'
      })
      const p = r.data
      if (!p) return
      setPo(prev => ({
        ...prev,
        items: prev.items.map((ln, idx) => (idx !== lineIdx ? ln : computeLine({
          ...ln,
          productCode: p.productCode,
          productName: p.productName,
          unitCode: p.unitCode || ln.unitCode,
          unitPrice: Number(p.sellPrice) || 0,
          discountAmount: (Number(p.discountVnd) || 0) * (Number(ln.qty) || 1),
          vatRate: Number(p.vatRate ?? 10)
        })))
      }))
    } catch { /* keep manual prices */ }
  }

  const addProductsToPo = async (chosenProducts) => {
    if (!chosenProducts || chosenProducts.length === 0) return
    const area = po.areaCode || 'ALL'
    const grp = po.customerGrpCode || 'ALL'
    const startIdx = (po.items || []).length
    const baseAdded = []
    for (const p of chosenProducts) {
      await ensureUnitsForProduct(p)
      baseAdded.push(computeLine({
        productCode: p.code,
        productName: p.name,
        unitCode: p.uom || 'cái',
        qty: 1,
        unitPrice: Number(p.salePrice) || 0,
        discountAmount: 0,
        vatRate: 10,
        remark: ''
      }))
    }
    setPo(prev => ({ ...prev, items: [...prev.items, ...baseAdded] }))
    chosenProducts.forEach((p, offset) => {
      resolveLinePricing(startIdx + offset, p.code, p.uom || 'cái', area, grp)
    })
  }

  const updateLine = (idx, patch) => {
    setPo(prev => ({
      ...prev,
      items: prev.items.map((ln, i) => (i === idx ? computeLine({ ...ln, ...patch }) : ln))
    }))
  }

  const removeLine = (idx) => {
    setPo(prev => ({ ...prev, items: prev.items.filter((_, i) => i !== idx) }))
  }

  const summary = useMemo(() => {
    const lines = po.items || []
    let sumGross = 0, sumLineDisc = 0, sumVat = 0
    for (const raw of lines) {
      const l = computeLine(raw)
      sumGross += Math.round(l.qty * l.unitPrice)
      sumLineDisc += l.discountAmount
      sumVat += l.vatAmount
    }
    const headerDiscount = Math.max(0, Number(po.headerDiscountAmount) || 0)
    const totalDiscount = sumLineDisc + headerDiscount
    const grandTotal = sumGross + sumVat
    const afterDiscount = grandTotal - totalDiscount
    const paid = Number(po.totalValPaid) || 0
    const remain = Math.round(afterDiscount - paid)
    const paidPct = afterDiscount > 0 ? Math.min(100, Math.round((paid / afterDiscount) * 100)) : 0
    return { subTotal: sumGross, lineDiscount: sumLineDisc, headerDiscount, totalDiscount, totalVat: sumVat, grandTotal, afterDiscount, paid, remain, paidPct }
  }, [po])

  useVinaPageExport({
    title: isNew ? 'Lập đơn PO mới' : `Đơn PO ${po.orderPoNo}`,
    onExportExcel: () => api.exportTableExcel({
      title: `Chi tiết Đơn đặt hàng Đại lý ${po.orderPoNo}`,
      subtitle: `Đại lý: ${po.dealerSubName || po.dealerCode || '—'} · Tổng sau CK: ${fmtMoney(summary.afterDiscount)}`,
      fileName: `MiniPIM-${po.orderPoNo || 'OrderPO'}.xlsx`,
      headers: ['#', 'Mã SKU', 'Tên hàng hóa', 'ĐVT', 'SL', 'Đơn giá', 'CK dòng', 'VAT %', 'Thành tiền'],
      rows: (po.items || []).map((ln, i) => [i + 1, ln.productCode, ln.productName, ln.unitCode, ln.qty, ln.unitPrice, ln.discountAmount, ln.vatRate, ln.lineTotal])
    }),
    onExportPdf: () => api.exportTablePdf({
      title: `ĐƠN ĐẶT HÀNG ĐẠI LÝ — ${po.orderPoNo}`,
      subtitle: `Đại lý: ${po.dealerSubName || po.dealerCode || '—'} · Ngày: ${po.orderDate || '—'} · Trạng thái: ${po.ordStatus}`,
      fileName: `MiniPIM-${po.orderPoNo || 'OrderPO'}.pdf`,
      headers: ['#', 'Mã SKU', 'Tên hàng hóa', 'ĐVT', 'SL', 'Đơn giá', 'Thành tiền'],
      rows: (po.items || []).map((ln, i) => [i + 1, ln.productCode, ln.productName, ln.unitCode, ln.qty, fmtMoney(ln.unitPrice), fmtMoney(ln.lineTotal)])
    })
  }, [po, summary, isNew])

  const savePo = async () => {
    if ((po.items || []).length === 0) {
      setMsg({ ok: false, text: 'Vui lòng thêm ít nhất 1 dòng hàng hóa (SKU) vào đơn đặt hàng!' })
      setTab('lines')
      return
    }
    setSaving(true)
    setMsg(null)
    try {
      const res = await api.saveOrderPo({
        id: po.id || 0,
        orderPoNo: po.orderPoNo,
        areaCode: po.areaCode,
        areaName: po.areaName,
        dealerCode: po.dealerCode,
        dealerSubName: po.dealerSubName,
        customerCode: po.customerCode || po.dealerCode,
        ordStatus: po.ordStatus,
        orderDate: po.orderDate,
        remark: po.remark,
        headerDiscountAmount: Number(po.headerDiscountAmount) || 0,
        totalValPaid: Number(po.totalValPaid) || 0,
        items: po.items.map(l => ({
          productCode: l.productCode,
          productName: l.productName,
          unitCode: l.unitCode || 'cái',
          qty: Number(l.qty) || 1,
          unitPrice: Number(l.unitPrice) || 0,
          discountAmount: Number(l.discountAmount) || 0,
          vatRate: Number(l.vatRate ?? 10),
          remark: l.remark || ''
        }))
      })
      const savedId = res.data?.id || res.data?.order?.id || po.id
      setMsg({ ok: true, text: `Đã lưu đơn đặt hàng "${po.orderPoNo}" (${po.items.length} dòng SKU)!` })
      if (isNew && savedId) {
        navigate(`/order-pos/${savedId}`, { replace: true })
      } else if (savedId) {
        await loadPo(savedId, customers)
      }
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setSaving(false)
    }
  }

  const runApprove = async () => {
    try {
      const r = await api.approveOrderPo(po.id)
      setMsg({ ok: true, text: r.data?.message || 'Đã phê duyệt đơn đặt hàng PO!' })
      await loadPo(po.id, customers)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const runChangeStatus = async (status) => {
    try {
      await api.changeOrderPoStatus(po.id, status)
      setMsg({ ok: true, text: `Đã chuyển trạng thái đơn sang ${status}!` })
      await loadPo(po.id, customers)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const runDelete = async () => {
    if (!window.confirm(`Xóa đơn đặt hàng ${po.orderPoNo}?`)) return
    try {
      await api.deleteOrderPo(po.id)
      navigate('/orders')
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <div data-testid="order-po-detail-page">
      <div className="card" style={{ padding: '14px 18px', marginBottom: 14 }}>
        <div className="toolbar" style={{ marginBottom: 0, gap: 10 }}>
          <button type="button" className="btn ghost sm" onClick={() => navigate('/orders')}>
            ← Danh sách Đơn PO
          </button>
          <div style={{ minWidth: 0, flex: '1 1 240px' }}>
            <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
              <h1 style={{ margin: 0, fontSize: 19 }}>
                {isNew ? 'Lập Đơn đặt hàng Đại lý (PO) mới' : `Đơn đặt hàng ${po.orderPoNo}`}
              </h1>
              <OrderStatusBadge status={po.ordStatus} />
            </div>
            <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>
              Ngày lập: {po.orderDate || '—'} · Đại lý: {po.dealerSubName || po.dealerCode || 'Chưa chọn'} · {(po.items || []).length} dòng SKU
            </div>
          </div>
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            {!isNew && po.ordStatus === 'PENDING' && (
              <button type="button" className="btn success sm" onClick={runApprove}>Phê duyệt đơn</button>
            )}
            {!isNew && po.ordStatus === 'APPROVE' && (
              <button type="button" className="btn sm" onClick={() => runChangeStatus('DELIVERY')}>Bắt đầu giao hàng</button>
            )}
            {!isNew && po.ordStatus === 'DELIVERY' && (
              <button type="button" className="btn success sm" onClick={() => runChangeStatus('FINISH')}>Xác nhận hoàn thành</button>
            )}
            <button type="button" className="btn" disabled={saving || loading} onClick={savePo}>
              {saving ? 'Đang lưu…' : 'Lưu đơn PO'}
            </button>
          </div>
        </div>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {!loading && (
        <>
          <div className="card" style={{ padding: '14px 18px', marginBottom: 14 }}>
            {po.ordStatus === 'CANCEL' ? (
              <div className="flash err" style={{ marginBottom: 0 }}>Đơn đặt hàng này đã bị hủy.</div>
            ) : (
              <WorkflowStepper steps={PO_STEPS} currentIdx={STATUS_TO_STEP[po.ordStatus] ?? 0} />
            )}
          </div>

          <div className="kpi-grid" style={{ marginBottom: 14 }}>
            <div className="kpi"><div className="kpi-label">Tiền hàng (trước VAT)</div><div className="kpi-val tnum">{fmtMoney(summary.subTotal)}</div></div>
            <div className="kpi"><div className="kpi-label">Thuế VAT</div><div className="kpi-val tnum">{fmtMoney(summary.totalVat)}</div></div>
            <div className="kpi"><div className="kpi-label">Tổng chiết khấu</div><div className="kpi-val tnum" style={{ color: 'var(--warn)' }}>{fmtMoney(summary.totalDiscount)}</div></div>
            <div className="kpi"><div className="kpi-label">Tổng thanh toán sau CK</div><div className="kpi-val tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(summary.afterDiscount)}</div></div>
            <div className="kpi"><div className="kpi-label">Đã thanh toán ({summary.paidPct}%)</div><div className="kpi-val tnum" style={{ color: 'var(--ok)' }}>{fmtMoney(summary.paid)}</div></div>
            <div className="kpi"><div className="kpi-label">Còn phải thu</div><div className="kpi-val tnum">{fmtMoney(summary.remain)}</div></div>
          </div>
        </>
      )}

      <div className="tabs" role="tablist">
        <button type="button" role="tab" aria-selected={tab === 'general'} className={`tab-btn ${tab === 'general' ? 'active' : ''}`} onClick={() => setTab('general')}>
          1. Thông tin chung &amp; Đại lý
        </button>
        <button type="button" role="tab" aria-selected={tab === 'lines'} className={`tab-btn ${tab === 'lines' ? 'active' : ''}`} onClick={() => setTab('lines')}>
          2. Chi tiết dòng SKU &amp; Bảng giá ({(po.items || []).length})
        </button>
        <button type="button" role="tab" aria-selected={tab === 'workflow'} className={`tab-btn ${tab === 'workflow' ? 'active' : ''}`} onClick={() => setTab('workflow')}>
          3. Phê duyệt, Giao nhận &amp; Công nợ
        </button>
      </div>

      {loading ? (
        <div className="card muted center" style={{ padding: 28 }}>Đang tải chi tiết đơn đặt hàng PO…</div>
      ) : (
        <>
          {tab === 'general' && (
            <div className="card">
              <h2 style={{ marginBottom: 12 }}>Thông tin chứng từ &amp; Đại lý đặt hàng</h2>
              <div className="form-grid-3">
                <Field label="Số đơn hàng PO *"><input value={po.orderPoNo || ''} onChange={e => setPo({ ...po, orderPoNo: e.target.value })} placeholder="VD: PO-2026-0099" /></Field>
                <Field label="Ngày lập đơn"><input type="date" value={po.orderDate || ''} onChange={e => setPo({ ...po, orderDate: e.target.value })} /></Field>
                <Field label="Trạng thái đơn">
                  <select value={po.ordStatus} onChange={e => setPo({ ...po, ordStatus: e.target.value })}>
                    <option value="PENDING">Chờ duyệt (PENDING)</option>
                    <option value="APPROVE">Đã duyệt (APPROVE)</option>
                    <option value="DELIVERY">Đang giao hàng (DELIVERY)</option>
                    <option value="FINISH">Hoàn thành (FINISH)</option>
                    <option value="CANCEL">Đã hủy (CANCEL)</option>
                  </select>
                </Field>
              </div>
              <div className="form-grid-2" style={{ marginTop: 12 }}>
                <Field label="Đại lý / Khách hàng">
                  <div className="input-group">
                    <input value={po.dealerCode ? `${po.dealerCode} — ${po.dealerSubName || ''}` : ''} readOnly placeholder="Chọn đại lý…" />
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('dealer')}>Chọn…</button>
                  </div>
                </Field>
                <Field label="Khu vực thị trường">
                  <div className="input-group">
                    <input value={po.areaCode ? `${po.areaCode} — ${po.areaName || ''}` : ''} readOnly placeholder="Chọn khu vực…" />
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('area')}>Chọn…</button>
                  </div>
                </Field>
              </div>
              <div className="form-grid-3" style={{ marginTop: 12 }}>
                <Field label="Chiết khấu thêm toàn đơn (VNĐ)">
                  <input type="number" min="0" value={po.headerDiscountAmount ?? 0} onChange={e => setPo({ ...po, headerDiscountAmount: e.target.value })} />
                </Field>
                <Field label="Số tiền đã thanh toán (VNĐ)">
                  <input type="number" min="0" value={po.totalValPaid ?? 0} onChange={e => setPo({ ...po, totalValPaid: e.target.value })} />
                </Field>
                <Field label="Nhóm khách hàng áp giá">
                  <input value={po.customerGrpCode || 'DAILY'} onChange={e => setPo({ ...po, customerGrpCode: e.target.value })} />
                </Field>
              </div>
              <div style={{ marginTop: 12 }}>
                <Field label="Ghi chú đơn hàng / Điều khoản giao nhận">
                  <textarea rows={3} value={po.remark || ''} onChange={e => setPo({ ...po, remark: e.target.value })} placeholder="Ghi chú giao nhận, công nợ, hướng dẫn đóng gói…" />
                </Field>
              </div>
            </div>
          )}

          {tab === 'lines' && (
            <div className="card">
              <div className="toolbar" style={{ marginBottom: 10 }}>
                <div>
                  <h2 style={{ margin: 0 }}>Danh sách dòng hàng hóa SKU ({(po.items || []).length} dòng)</h2>
                  <div className="muted" style={{ fontSize: 12 }}>Tự động áp bảng giá quy cách SpecPrice theo Khu vực ({po.areaCode || 'ALL'}) và Nhóm KH ({po.customerGrpCode || 'ALL'})</div>
                </div>
                <div className="sp" />
                <button type="button" className="btn sm" onClick={() => setPicker('product_multi')}>+ Chọn nhiều SKU</button>
                <button
                  type="button"
                  className="btn ghost sm"
                  onClick={() => setPo(prev => ({
                    ...prev,
                    items: [...prev.items, computeLine({ productCode: '', productName: '', unitCode: 'cái', qty: 1, unitPrice: 0, discountAmount: 0, vatRate: 10, remark: '' })]
                  }))}
                >
                  + Thêm dòng trống
                </button>
              </div>

              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th style={{ width: 34 }}>#</th>
                      <th style={{ minWidth: 165 }}>Mã SKU</th>
                      <th style={{ minWidth: 200 }}>Tên hàng hóa</th>
                      <th style={{ width: 115 }}>ĐVT</th>
                      <th style={{ width: 85 }} className="right">SL</th>
                      <th style={{ width: 130 }} className="right">Đơn giá</th>
                      <th style={{ width: 120 }} className="right">CK dòng</th>
                      <th style={{ width: 82 }} className="right">VAT %</th>
                      <th style={{ width: 135 }} className="right">Thành tiền</th>
                      <th style={{ width: 42 }}></th>
                    </tr>
                  </thead>
                  <tbody>
                    {(po.items || []).map((ln, idx) => {
                      const unitChoices = productUnitsMap[ln.productCode] || [ln.unitCode || 'cái']
                      return (
                        <tr key={idx}>
                          <td>{idx + 1}</td>
                          <td>
                            <div className="input-group">
                              <input value={ln.productCode} onChange={e => updateLine(idx, { productCode: e.target.value })} placeholder="SKU" />
                              <button type="button" className="btn ghost xs" onClick={() => setPicker({ lineIdx: idx })}>…</button>
                            </div>
                          </td>
                          <td><input value={ln.productName} onChange={e => updateLine(idx, { productName: e.target.value })} placeholder="Tên hàng hóa" /></td>
                          <td>
                            <select
                              value={ln.unitCode || ''}
                              onChange={e => {
                                const nextUnit = e.target.value
                                updateLine(idx, { unitCode: nextUnit })
                                if (ln.productCode) resolveLinePricing(idx, ln.productCode, nextUnit, po.areaCode || 'ALL', po.customerGrpCode || 'ALL')
                              }}
                            >
                              {!ln.unitCode && unitChoices.length === 0 && <option value="">— ĐVT —</option>}
                              {Array.from(new Set([ln.unitCode, ...unitChoices].filter(Boolean))).map(u => <option key={u} value={u}>{u}</option>)}
                            </select>
                          </td>
                          <td><input type="number" min="0.001" step="1" className="right" value={ln.qty} onChange={e => updateLine(idx, { qty: e.target.value })} /></td>
                          <td><input type="number" min="0" className="right" value={ln.unitPrice} onChange={e => updateLine(idx, { unitPrice: e.target.value })} /></td>
                          <td><input type="number" min="0" className="right" value={ln.discountAmount} onChange={e => updateLine(idx, { discountAmount: e.target.value })} /></td>
                          <td>
                            <select value={ln.vatRate} onChange={e => updateLine(idx, { vatRate: Number(e.target.value) })}>
                              <option value={10}>10%</option>
                              <option value={8}>8%</option>
                              <option value={5}>5%</option>
                              <option value={0}>0%</option>
                            </select>
                          </td>
                          <td className="right tnum" style={{ fontWeight: 700, whiteSpace: 'nowrap' }}>{fmtMoney(ln.lineTotal)}</td>
                          <td className="center"><button type="button" className="btn gray xs" onClick={() => removeLine(idx)}>×</button></td>
                        </tr>
                      )
                    })}
                    {(po.items || []).length === 0 && (
                      <tr><td colSpan={10} className="muted center" style={{ padding: 24 }}>Chưa có dòng sản phẩm nào. Nhấn <b>+ Chọn nhiều SKU</b> để thêm hàng hóa và tự động áp bảng giá quy cách.</td></tr>
                    )}
                  </tbody>
                </table>
              </div>
            </div>
          )}

          {tab === 'workflow' && (
            <div className="split-2">
              <div className="card">
                <h3 style={{ marginBottom: 10 }}>Điều phối Phê duyệt &amp; Trạng thái giao hàng</h3>
                <div className="dl">
                  <div className="dl-item"><span className="k">Số đơn PO</span><span className="v mono">{po.orderPoNo}</span></div>
                  <div className="dl-item"><span className="k">Trạng thái hiện tại</span><span className="v"><OrderStatusBadge status={po.ordStatus} /></span></div>
                  <div className="dl-item"><span className="k">Người tạo đơn</span><span className="v">{po.createBy || 'system'}</span></div>
                  <div className="dl-item"><span className="k">Người phê duyệt</span><span className="v">{po.approvedBy || 'Chưa phê duyệt'}</span></div>
                </div>
                {!isNew && (
                  <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginTop: 12 }}>
                    {po.ordStatus === 'PENDING' && (
                      <>
                        <button type="button" className="btn success sm" onClick={runApprove}>Phê duyệt đơn (APPROVE)</button>
                        <button type="button" className="btn warning sm" onClick={() => runChangeStatus('CANCEL')}>Hủy đơn (CANCEL)</button>
                      </>
                    )}
                    {po.ordStatus === 'APPROVE' && (
                      <button type="button" className="btn sm" onClick={() => runChangeStatus('DELIVERY')}>Chuyển Đang giao (DELIVERY)</button>
                    )}
                    {po.ordStatus === 'DELIVERY' && (
                      <button type="button" className="btn success sm" onClick={() => runChangeStatus('FINISH')}>Xác nhận Hoàn thành (FINISH)</button>
                    )}
                    {(po.ordStatus === 'PENDING' || po.ordStatus === 'CANCEL') && (
                      <button type="button" className="btn danger sm" onClick={runDelete}>Xóa đơn hàng</button>
                    )}
                  </div>
                )}
              </div>

              <div className="card">
                <h3 style={{ marginBottom: 10 }}>Đối chiếu Công nợ &amp; Thanh toán Đại lý</h3>
                <div className="dl">
                  <div className="dl-item"><span className="k">Tổng tiền hàng (chưa VAT)</span><span className="v tnum">{fmtMoney(summary.subTotal)}</span></div>
                  <div className="dl-item"><span className="k">Tổng thuế VAT</span><span className="v tnum">{fmtMoney(summary.totalVat)}</span></div>
                  <div className="dl-item"><span className="k">Chiết khấu dòng + toàn đơn</span><span className="v tnum" style={{ color: 'var(--warn)' }}>-{fmtMoney(summary.totalDiscount)}</span></div>
                  <div className="dl-item"><span className="k">Tổng phải thanh toán</span><span className="v tnum" style={{ fontWeight: 800, color: 'var(--brand)' }}>{fmtMoney(summary.afterDiscount)}</span></div>
                  <div className="dl-item"><span className="k">Đã thanh toán</span><span className="v tnum" style={{ color: 'var(--ok)' }}>{fmtMoney(summary.paid)}</span></div>
                  <div className="dl-item"><span className="k">Công nợ còn lại</span><span className="v tnum" style={{ fontWeight: 700 }}>{fmtMoney(summary.remain)}</span></div>
                </div>
                <div style={{ marginTop: 12 }}>
                  <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: 12, marginBottom: 4 }}>
                    <span className="muted">Tiến độ thanh toán công nợ</span>
                    <strong className="tnum">{summary.paidPct}%</strong>
                  </div>
                  <div style={{ height: 10, borderRadius: 99, background: '#e2e8f0', overflow: 'hidden' }}>
                    <div style={{ width: `${summary.paidPct}%`, height: '100%', background: 'var(--brand)', transition: 'width .2s' }} />
                  </div>
                </div>
              </div>
            </div>
          )}
        </>
      )}

      {picker === 'dealer' && (
        <PopupPickerModal
          title="Chọn Đại lý / Khách hàng"
          rows={customers}
          rowKey={r => r.customerCode}
          columns={[
            { label: 'Mã KH', key: 'customerCode', mono: true },
            { label: 'Tên khách hàng / Đại lý', key: 'customerName' },
            { label: 'Nhóm KH', key: 'customerGrpName' },
            { label: 'Khu vực', key: 'areaName' }
          ]}
          onPick={d => {
            setPo(prev => ({
              ...prev,
              dealerCode: d.customerCode,
              dealerSubName: d.customerName,
              customerCode: d.customerCode,
              customerGrpCode: d.customerGrpCode || 'ALL',
              areaCode: prev.areaCode || d.areaCode || '',
              areaName: prev.areaName || d.areaName || ''
            }))
            setPicker(null)
          }}
          onClose={() => setPicker(null)}
        />
      )}

      {picker === 'area' && (
        <PopupPickerModal
          title="Chọn Khu vực thị trường"
          rows={areas}
          rowKey={r => r.areaCode}
          columns={[{ label: 'Mã', key: 'areaCode', mono: true }, { label: 'Cây địa bàn', key: 'hlevelTitle' }]}
          onPick={a => { setPo(prev => ({ ...prev, areaCode: a.areaCode, areaName: a.areaName })); setPicker(null) }}
          onClose={() => setPicker(null)}
        />
      )}

      {picker === 'product_multi' && (
        <PopupPickerModal
          title="Chọn nhiều Hàng hóa (SKU) vào đơn PO"
          rows={products}
          multi
          rowKey={r => r.code}
          columns={[
            { label: 'Mã hàng', key: 'code', mono: true },
            { label: 'Tên hàng hóa', key: 'name' },
            { label: 'ĐVT', key: 'uom' },
            { label: 'Giá niêm yết', right: true, render: r => fmtMoney(r.salePrice) }
          ]}
          onPickMany={async (chosen) => { setPicker(null); await addProductsToPo(chosen) }}
          onClose={() => setPicker(null)}
        />
      )}

      {picker && typeof picker === 'object' && picker.lineIdx !== undefined && (
        <PopupPickerModal
          title="Chọn Hàng hóa cho dòng đơn"
          rows={products}
          rowKey={r => r.code}
          columns={[
            { label: 'Mã hàng', key: 'code', mono: true },
            { label: 'Tên hàng hóa', key: 'name' },
            { label: 'ĐVT', key: 'uom' },
            { label: 'Giá bán', right: true, render: r => fmtMoney(r.salePrice) }
          ]}
          onPick={async (p) => {
            const targetIdx = picker.lineIdx
            setPicker(null)
            await ensureUnitsForProduct(p)
            updateLine(targetIdx, { productCode: p.code, productName: p.name, unitCode: p.uom || 'cái', unitPrice: Number(p.salePrice) || 0 })
            await resolveLinePricing(targetIdx, p.code, p.uom || 'cái', po.areaCode || 'ALL', po.customerGrpCode || 'ALL')
          }}
          onClose={() => setPicker(null)}
        />
      )}
    </div>
  )
}
