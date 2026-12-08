import React, { useEffect, useMemo, useState } from 'react'
import { api, fmtMoney } from '../api'
import { DetailDrawer, Field, Flash, Modal, OrderStatusBadge, Pagination, PopupPickerModal } from '../components/UiKit'
import { WorkflowStepper } from '../components/EnterprisePrimitives'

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

export default function OrderPosPage() {
  const [data, setData] = useState({ items: [], count: 0, totals: {} })
  const [areas, setAreas] = useState([])
  const [customers, setCustomers] = useState([])
  const [products, setProducts] = useState([])
  const [productUnitsMap, setProductUnitsMap] = useState({})
  const [msg, setMsg] = useState(null)

  const [q, setQ] = useState('')
  const [areaCode, setAreaCode] = useState('')
  const [ordStatus, setOrdStatus] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)

  const [detailPo, setDetailPo] = useState(null)
  const [editing, setEditing] = useState(null)
  const [picker, setPicker] = useState(null) // 'dealer' | 'area' | 'product_multi' | { lineIdx }

  const load = async () => {
    try {
      const r = await api.orderPos({ q: q.trim(), areaCode, ordStatus })
      setData(r.data || { items: [], count: 0, totals: {} })
      setPage(1)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  useEffect(() => {
    load()
    api.areas().then(r => setAreas(r.data || [])).catch(() => {})
    api.customers().then(r => setCustomers(r.data || [])).catch(() => {})
    api.products().then(r => setProducts(r.data || [])).catch(() => {})
  }, [])

  const items = data.items || []
  const paged = useMemo(() => items.slice((page - 1) * pageSize, page * pageSize), [items, page, pageSize])

  const openDetail = async (row) => {
    setDetailPo(row)
    try {
      const r = await api.orderPo(row.id)
      if (r.data) setDetailPo(r.data)
    } catch { /* keep row snapshot */ }
  }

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
      setEditing(prev => {
        if (!prev) return prev
        const nextItems = prev.items.map((ln, idx) => {
          if (idx !== lineIdx) return ln
          return computeLine({
            ...ln,
            productCode: p.productCode,
            productName: p.productName,
            unitCode: p.unitCode || ln.unitCode,
            unitPrice: Number(p.sellPrice) || 0,
            discountAmount: (Number(p.discountVnd) || 0) * (Number(ln.qty) || 1),
            vatRate: Number(p.vatRate ?? 10)
          })
        })
        return { ...prev, items: nextItems }
      })
    } catch { /* keep manual prices */ }
  }

  const openEditorForPo = async (po) => {
    let full = po
    if (po?.id) {
      try {
        const r = await api.orderPo(po.id)
        if (r.data) full = r.data
      } catch { /* fallback */ }
    }
    const cust = customers.find(c => c.customerCode === (full.dealerCode || full.customerCode))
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

    setEditing({
      ...full,
      customerGrpCode: cust?.customerGrpCode || 'DAILY',
      headerDiscountAmount: headerExtraDisc,
      items: rawLines
    })
  }

  const addProductsToPo = async (chosenProducts) => {
    if (!editing || !chosenProducts || chosenProducts.length === 0) return
    const area = editing.areaCode || 'ALL'
    const grp = editing.customerGrpCode || 'ALL'
    const startIdx = editing.items.length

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
    setEditing(prev => ({ ...prev, items: [...prev.items, ...baseAdded] }))

    // Tự động tra bảng giá SpecPrice theo khu vực & nhóm đại lý cho từng dòng mới
    chosenProducts.forEach((p, offset) => {
      resolveLinePricing(startIdx + offset, p.code, p.uom || 'cái', area, grp)
    })
  }

  const updateLine = (idx, patch) => {
    setEditing(prev => {
      const nextItems = prev.items.map((ln, i) => (i === idx ? computeLine({ ...ln, ...patch }) : ln))
      return { ...prev, items: nextItems }
    })
  }

  const removeLine = (idx) => {
    setEditing(prev => ({ ...prev, items: prev.items.filter((_, i) => i !== idx) }))
  }

  const summary = useMemo(() => {
    if (!editing) return { subTotal: 0, lineDiscount: 0, headerDiscount: 0, totalDiscount: 0, totalVat: 0, grandTotal: 0, afterDiscount: 0, remain: 0 }
    const lines = editing.items || []
    if (lines.length === 0) {
      const gross = Number(editing.totalValOrdActual) || 0
      const disc = Number(editing.totalValDiscountActual) || 0
      const after = gross - disc
      const remain = Math.round(after - (Number(editing.totalValPaid) || 0))
      return { subTotal: gross, lineDiscount: 0, headerDiscount: disc, totalDiscount: disc, totalVat: 0, grandTotal: gross, afterDiscount: after, remain }
    }
    let sumGross = 0, sumLineDisc = 0, sumVat = 0
    for (const raw of lines) {
      const l = computeLine(raw)
      sumGross += Math.round(l.qty * l.unitPrice)
      sumLineDisc += l.discountAmount
      sumVat += l.vatAmount
    }
    const headerDiscount = Math.max(0, Number(editing.headerDiscountAmount) || 0)
    const totalDiscount = sumLineDisc + headerDiscount
    const grandTotal = sumGross + sumVat
    const afterDiscount = grandTotal - totalDiscount
    const remain = Math.round(afterDiscount - (Number(editing.totalValPaid) || 0))
    return {
      subTotal: sumGross,
      lineDiscount: sumLineDisc,
      headerDiscount,
      totalDiscount,
      totalVat: sumVat,
      grandTotal,
      afterDiscount,
      remain
    }
  }, [editing])

  const approve = async (id) => {
    try {
      const r = await api.approveOrderPo(id)
      setMsg({ ok: true, text: r.data?.message || 'Đã duyệt đơn hàng PO!' })
      if (detailPo?.id === id && r.data?.order) setDetailPo(r.data.order)
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const changeStatus = async (id, status) => {
    try {
      const r = await api.changeOrderPoStatus(id, status)
      setMsg({ ok: true, text: `Đã chuyển trạng thái đơn sang ${status}!` })
      if (detailPo?.id === id && r.data?.order) setDetailPo(r.data.order)
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const removePo = async (id) => {
    try {
      await api.deleteOrderPo(id)
      setMsg({ ok: true, text: 'Đã xóa đơn hàng PO!' })
      if (detailPo?.id === id) setDetailPo(null)
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const savePo = async () => {
    if (!editing) return
    if ((editing.items || []).length === 0) {
      setMsg({ ok: false, text: 'Vui lòng thêm ít nhất 1 dòng hàng hóa (SKU) vào đơn đặt hàng!' })
      return
    }
    try {
      await api.saveOrderPo({
        id: editing.id || 0,
        orderPoNo: editing.orderPoNo,
        areaCode: editing.areaCode,
        areaName: editing.areaName,
        dealerCode: editing.dealerCode,
        dealerSubName: editing.dealerSubName,
        customerCode: editing.customerCode || editing.dealerCode,
        ordStatus: editing.ordStatus,
        orderDate: editing.orderDate,
        remark: editing.remark,
        headerDiscountAmount: Number(editing.headerDiscountAmount) || 0,
        totalValPaid: Number(editing.totalValPaid) || 0,
        items: editing.items.map(l => ({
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
      setMsg({ ok: true, text: `Đã lưu đơn đặt hàng "${editing.orderPoNo}" (${editing.items.length} dòng SKU)!` })
      setEditing(null)
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Đơn đặt hàng Đại lý (PO)</h1>
          <div className="muted" style={{ fontSize: 12 }}>Quản lý đơn đặt hàng nhiều dòng SKU, tự động tính chiết khấu, thuế VAT, phê duyệt và công nợ đại lý</div>
        </div>
        <div className="sp" />
        <button
          className="btn ghost sm"
          onClick={async () => {
            try {
              await api.exportTableExcel({
                title: 'Danh sach Don dat hang PO',
                fileName: 'MiniPIM-OrderPO.xlsx',
                headers: ['Số PO', 'Ngày lập', 'Khu vực', 'Đại lý', 'VAT', 'Sau CK', 'Đã trả', 'Còn lại', 'Trạng thái'],
                rows: items.map(o => [
                  o.orderPoNo, o.orderDate || '', o.areaName || o.areaCode || '', o.dealerSubName || o.dealerCode || '',
                  o.totalVatAmount ?? 0, o.totalPriceAfterDiscount ?? 0, o.totalValPaid ?? 0, o.totalValRemain ?? 0, o.ordStatus
                ])
              })
            } catch (e) { setMsg({ ok: false, text: e.message }) }
          }}
        >
          Xuất Excel (.xlsx)
        </button>
        <button
          className="btn ghost sm"
          onClick={async () => {
            try {
              await api.exportTablePdf({
                title: 'DANH SÁCH ĐƠN ĐẶT HÀNG ĐẠI LÝ (PO)',
                fileName: 'MiniPIM-OrderPO.pdf',
                headers: ['Số PO', 'Ngày lập', 'Khu vực', 'Đại lý', 'Sau CK', 'Đã trả', 'Còn lại', 'Trạng thái'],
                rows: items.map(o => [
                  o.orderPoNo, o.orderDate || '—', o.areaName || o.areaCode || '—', o.dealerSubName || o.dealerCode || '—',
                  fmtMoney(o.totalPriceAfterDiscount), fmtMoney(o.totalValPaid), fmtMoney(o.totalValRemain), o.ordStatus
                ])
              })
            } catch (e) { setMsg({ ok: false, text: e.message }) }
          }}
        >
          In / Tải PDF
        </button>
        <button className="btn" onClick={() => setEditing(EMPTY_PO())}>+ Lập đơn PO</button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="kpi-grid" style={{ marginBottom: 14 }}>
        <div className="kpi"><div className="kpi-label">Số đơn PO</div><div className="kpi-val">{data.count || 0}</div></div>
        <div className="kpi"><div className="kpi-label">Tổng giá trị đơn</div><div className="kpi-val tnum">{fmtMoney(data.totals?.ttotalValOrdActual)}</div></div>
        <div className="kpi"><div className="kpi-label">Chiết khấu</div><div className="kpi-val tnum" style={{ color: 'var(--warn)' }}>{fmtMoney(data.totals?.ttotalValDiscountActual)}</div></div>
        <div className="kpi"><div className="kpi-label">TT sau chiết khấu</div><div className="kpi-val tnum" style={{ color: 'var(--info)' }}>{fmtMoney(data.totals?.ttotalPriceAfterDiscount)}</div></div>
        <div className="kpi"><div className="kpi-label">Đã thanh toán</div><div className="kpi-val tnum" style={{ color: 'var(--ok)' }}>{fmtMoney(data.totals?.ttotalValPaid)}</div></div>
        <div className="kpi"><div className="kpi-label">Còn phải thu</div><div className="kpi-val tnum">{fmtMoney(data.totals?.ttotalValRemain)}</div></div>
      </div>

      <div className="card">
        <div className="form-grid" style={{ marginBottom: 0 }}>
          <Field label="Tìm kiếm (Số PO / Đại lý / Sản phẩm)">
            <input value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load()} placeholder="VD: PO-2026..." />
          </Field>
          <Field label="Khu vực">
            <select value={areaCode} onChange={e => setAreaCode(e.target.value)}>
              <option value="">— Tất cả khu vực —</option>
              {areas.map(a => <option key={a.areaCode} value={a.areaCode}>{a.hlevelTitle}</option>)}
            </select>
          </Field>
          <Field label="Trạng thái đơn">
            <select value={ordStatus} onChange={e => setOrdStatus(e.target.value)}>
              <option value="">— Tất cả —</option>
              <option value="PENDING">Chờ duyệt</option>
              <option value="APPROVE">Đã duyệt</option>
              <option value="DELIVERY">Đang giao</option>
              <option value="FINISH">Hoàn thành</option>
              <option value="CANCEL">Đã hủy</option>
            </select>
          </Field>
          <div style={{ display: 'flex', alignItems: 'flex-end', gap: 6 }}>
            <button className="btn sm" onClick={load}>Tìm kiếm</button>
            <button className="btn gray sm" onClick={() => { setQ(''); setAreaCode(''); setOrdStatus('') }}>Đặt lại</button>
          </div>
        </div>
      </div>

      <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Số đơn PO</th>
                <th>Ngày lập</th>
                <th>Khu vực</th>
                <th>Đại lý</th>
                <th>Sản phẩm / Số dòng</th>
                <th className="right">VAT</th>
                <th className="right">Tổng sau CK</th>
                <th className="right">Đã trả</th>
                <th className="right">Còn lại</th>
                <th>Trạng thái</th>
                <th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {paged.map(o => (
                <tr key={o.id} className="tr-click" onClick={() => openDetail(o)}>
                  <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{o.orderPoNo}</td>
                  <td>{o.orderDate || '—'}</td>
                  <td>{o.areaName || o.areaCode || '—'}</td>
                  <td>
                    <div style={{ fontWeight: 600 }}>{o.dealerSubName || o.dealerCode || '—'}</div>
                    {o.dealerCode && <div className="muted mono" style={{ fontSize: 11 }}>{o.dealerCode}</div>}
                  </td>
                  <td>
                    <div>{o.productName || o.productCode || '—'}</div>
                    {o.itemCount > 0 && <span className="pill" style={{ fontSize: 10.5, marginTop: 2 }}>{o.itemCount} dòng SKU</span>}
                  </td>
                  <td className="right tnum">{fmtMoney(o.totalVatAmount)}</td>
                  <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(o.totalPriceAfterDiscount)}</td>
                  <td className="right tnum">{fmtMoney(o.totalValPaid)}</td>
                  <td className="right tnum">{fmtMoney(o.totalValRemain)}</td>
                  <td><OrderStatusBadge status={o.ordStatus} /></td>
                  <td className="right" style={{ whiteSpace: 'nowrap' }} onClick={e => e.stopPropagation()}>
                    {o.ordStatus === 'PENDING' && <button className="btn success sm" onClick={() => approve(o.id)}>Duyệt</button>}{' '}
                    {o.ordStatus === 'APPROVE' && <button className="btn sm" onClick={() => changeStatus(o.id, 'DELIVERY')}>Giao hàng</button>}{' '}
                    {o.ordStatus === 'DELIVERY' && <button className="btn success sm" onClick={() => changeStatus(o.id, 'FINISH')}>Hoàn thành</button>}{' '}
                    <button className="btn ghost sm" onClick={() => openEditorForPo(o)}>Sửa</button>{' '}
                    {(o.ordStatus === 'PENDING' || o.ordStatus === 'CANCEL') && (
                      <button className="btn gray sm" onClick={() => removePo(o.id)}>Xóa</button>
                    )}
                  </td>
                </tr>
              ))}
              {paged.length === 0 && <tr><td colSpan={11} className="muted center" style={{ padding: 24 }}>Không có đơn đặt hàng PO.</td></tr>}
            </tbody>
          </table>
        </div>
        <Pagination total={items.length} page={page} pageSize={pageSize} onPageChange={setPage} onPageSizeChange={s => { setPageSize(s); setPage(1) }} />
      </div>

      {/* PO Detail Slide-Over Drawer */}
      <DetailDrawer
        open={!!detailPo}
        wide
        title={detailPo ? `Đơn đặt hàng ${detailPo.orderPoNo}` : ''}
        subtitle={detailPo ? `Ngày lập: ${detailPo.orderDate || '—'} · Người tạo: ${detailPo.createBy || 'system'}` : ''}
        badges={detailPo && <OrderStatusBadge status={detailPo.ordStatus} />}
        onClose={() => setDetailPo(null)}
        footer={detailPo && (
          <>
            <button className="btn gray" onClick={() => setDetailPo(null)}>Đóng</button>
            {(detailPo.ordStatus === 'PENDING' || detailPo.ordStatus === 'CANCEL') && (
              <button className="btn danger" onClick={() => removePo(detailPo.id)}>Xóa đơn</button>
            )}
            <button className="btn ghost" onClick={() => { const cur = detailPo; setDetailPo(null); openEditorForPo(cur) }}>Chỉnh sửa đơn</button>
            {detailPo.ordStatus === 'PENDING' && (
              <>
                <button className="btn warning" onClick={() => changeStatus(detailPo.id, 'CANCEL')}>Hủy đơn</button>
                <button className="btn success" onClick={() => approve(detailPo.id)}>Phê duyệt đơn</button>
              </>
            )}
            {detailPo.ordStatus === 'APPROVE' && (
              <button className="btn" onClick={() => changeStatus(detailPo.id, 'DELIVERY')}>Bắt đầu giao hàng</button>
            )}
            {detailPo.ordStatus === 'DELIVERY' && (
              <button className="btn success" onClick={() => changeStatus(detailPo.id, 'FINISH')}>Xác nhận hoàn thành</button>
            )}
          </>
        )}
      >
        {detailPo && (
          <>
            {detailPo.ordStatus === 'CANCEL' ? (
              <div className="flash err">Đơn hàng này đã bị hủy.</div>
            ) : (
              <WorkflowStepper steps={PO_STEPS} currentIdx={STATUS_TO_STEP[detailPo.ordStatus] ?? 0} />
            )}

            <div className="dl">
              <div className="dl-item"><span className="k">Đại lý đặt hàng</span><span className="v">{detailPo.dealerSubName || detailPo.dealerCode || '—'}</span></div>
              <div className="dl-item"><span className="k">Mã đại lý</span><span className="v mono">{detailPo.dealerCode || '—'}</span></div>
              <div className="dl-item"><span className="k">Khu vực thị trường</span><span className="v">{detailPo.areaName || detailPo.areaCode || '—'}</span></div>
              <div className="dl-item"><span className="k">Người phê duyệt</span><span className="v">{detailPo.approvedBy || 'Chưa duyệt'}</span></div>
              <div className="dl-item"><span className="k">Tổng giá trị (gồm VAT)</span><span className="v tnum">{fmtMoney(detailPo.totalValOrdActual)}</span></div>
              <div className="dl-item"><span className="k">Tổng chiết khấu</span><span className="v tnum" style={{ color: 'var(--warn)' }}>{fmtMoney(detailPo.totalValDiscountActual)}</span></div>
              <div className="dl-item"><span className="k">Thuế VAT</span><span className="v tnum">{fmtMoney(detailPo.totalVatAmount)}</span></div>
              <div className="dl-item"><span className="k">Thành tiền sau CK</span><span className="v tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(detailPo.totalPriceAfterDiscount)}</span></div>
              <div className="dl-item"><span className="k">Đã thanh toán</span><span className="v tnum" style={{ color: 'var(--ok)' }}>{fmtMoney(detailPo.totalValPaid)}</span></div>
              <div className="dl-item"><span className="k">Còn phải thu</span><span className="v tnum">{fmtMoney(detailPo.totalValRemain)}</span></div>
            </div>

            <div className="section-h">
              <span>Chi tiết dòng hàng hóa ({(detailPo.items || []).length} SKU)</span>
            </div>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>#</th>
                    <th>Mã SKU</th>
                    <th>Tên hàng hóa</th>
                    <th>ĐVT</th>
                    <th className="right">SL</th>
                    <th className="right">Đơn giá</th>
                    <th className="right">CK dòng</th>
                    <th className="right">VAT</th>
                    <th className="right">Thành tiền</th>
                  </tr>
                </thead>
                <tbody>
                  {(detailPo.items || []).map(it => (
                    <tr key={it.id || it.lineNo}>
                      <td>{it.lineNo}</td>
                      <td className="mono" style={{ fontWeight: 700 }}>{it.productCode}</td>
                      <td>{it.productName}</td>
                      <td><span className="pill">{it.unitCode}</span></td>
                      <td className="right tnum">{it.qty}</td>
                      <td className="right tnum">{fmtMoney(it.unitPrice)}</td>
                      <td className="right tnum">{fmtMoney(it.discountAmount)}</td>
                      <td className="right tnum">{it.vatRate}% ({fmtMoney(it.vatAmount)})</td>
                      <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(it.lineTotal)}</td>
                    </tr>
                  ))}
                  {(!detailPo.items || detailPo.items.length === 0) && (
                    <tr><td colSpan={9} className="muted center">Đơn hàng không có dòng chi tiết SKU.</td></tr>
                  )}
                </tbody>
              </table>
            </div>

            {detailPo.remark && (
              <>
                <div className="section-h">Ghi chú đơn hàng</div>
                <p className="muted" style={{ margin: 0 }}>{detailPo.remark}</p>
              </>
            )}
          </>
        )}
      </DetailDrawer>

      {/* Multi-line PO Builder Modal */}
      {editing && (
        <Modal
          title={editing.id ? `Cập nhật đơn PO: ${editing.orderPoNo}` : 'Lập đơn đặt hàng đại lý nhiều dòng SKU'}
          onClose={() => setEditing(null)}
          xl
          footer={
            <>
              <div style={{ marginRight: 'auto', display: 'flex', gap: 10, flexWrap: 'wrap' }}>
                <span className="pill">Tiền hàng: <b>{fmtMoney(summary.subTotal)}</b></span>
                <span className="pill">VAT: <b>{fmtMoney(summary.totalVat)}</b></span>
                <span className="pill">Chiết khấu: <b>{fmtMoney(summary.totalDiscount)}</b></span>
                <span className="badge primary">Tổng sau CK: <b>{fmtMoney(summary.afterDiscount)}</b></span>
                <span className="pill">Còn lại: <b>{fmtMoney(summary.remain)}</b></span>
              </div>
              <button className="btn gray" onClick={() => setEditing(null)}>Đóng</button>
              <button className="btn" onClick={savePo}>Lưu đơn PO</button>
            </>
          }
        >
          <div className="form-grid-3">
            <Field label="Số đơn hàng *"><input value={editing.orderPoNo} onChange={e => setEditing({ ...editing, orderPoNo: e.target.value })} placeholder="VD: PO-2026-0099" /></Field>
            <Field label="Ngày lập đơn"><input type="date" value={editing.orderDate || ''} onChange={e => setEditing({ ...editing, orderDate: e.target.value })} /></Field>
            <Field label="Trạng thái">
              <select value={editing.ordStatus} onChange={e => setEditing({ ...editing, ordStatus: e.target.value })}>
                <option value="PENDING">Chờ duyệt</option>
                <option value="APPROVE">Đã duyệt</option>
                <option value="DELIVERY">Đang giao</option>
                <option value="FINISH">Hoàn thành</option>
                <option value="CANCEL">Đã hủy</option>
              </select>
            </Field>
          </div>

          <div className="form-grid-2" style={{ marginTop: 10 }}>
            <Field label="Đại lý / Khách hàng">
              <div className="input-group">
                <input value={editing.dealerCode ? `${editing.dealerCode} — ${editing.dealerSubName || ''}` : ''} readOnly placeholder="Chọn đại lý…" />
                <button type="button" className="btn ghost sm" onClick={() => setPicker('dealer')}>Chọn…</button>
              </div>
            </Field>
            <Field label="Khu vực thị trường">
              <div className="input-group">
                <input value={editing.areaCode ? `${editing.areaCode} — ${editing.areaName || ''}` : ''} readOnly placeholder="Chọn khu vực…" />
                <button type="button" className="btn ghost sm" onClick={() => setPicker('area')}>Chọn…</button>
              </div>
            </Field>
          </div>

          <div className="section-h">
            <span>Danh sách dòng hàng hóa ({(editing.items || []).length} SKU)</span>
            <div style={{ display: 'flex', gap: 6 }}>
              <button type="button" className="btn sm" onClick={() => setPicker('product_multi')}>+ Chọn nhiều SKU</button>
              <button
                type="button"
                className="btn ghost sm"
                onClick={() => setEditing(prev => ({
                  ...prev,
                  items: [...prev.items, computeLine({ productCode: '', productName: '', unitCode: 'cái', qty: 1, unitPrice: 0, discountAmount: 0, vatRate: 10, remark: '' })]
                }))}
              >
                + Thêm dòng trống
              </button>
            </div>
          </div>

          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th style={{ width: 34 }}>#</th>
                  <th style={{ minWidth: 160 }}>Mã SKU</th>
                  <th style={{ minWidth: 180 }}>Tên hàng hóa</th>
                  <th style={{ width: 110 }}>ĐVT</th>
                  <th style={{ width: 85 }} className="right">SL</th>
                  <th style={{ width: 125 }} className="right">Đơn giá</th>
                  <th style={{ width: 115 }} className="right">CK dòng</th>
                  <th style={{ width: 78 }} className="right">VAT %</th>
                  <th style={{ width: 125 }} className="right">Thành tiền</th>
                  <th style={{ width: 44 }}></th>
                </tr>
              </thead>
              <tbody>
                {(editing.items || []).map((ln, idx) => {
                  const unitChoices = productUnitsMap[ln.productCode] || [ln.unitCode || 'cái']
                  return (
                    <tr key={idx}>
                      <td>{idx + 1}</td>
                      <td>
                        <div className="input-group">
                          <input
                            value={ln.productCode}
                            onChange={e => updateLine(idx, { productCode: e.target.value })}
                            placeholder="SKU"
                          />
                          <button type="button" className="btn ghost xs" onClick={() => setPicker({ lineIdx: idx })}>…</button>
                        </div>
                      </td>
                      <td>
                        <input value={ln.productName} onChange={e => updateLine(idx, { productName: e.target.value })} placeholder="Tên hàng hóa" />
                      </td>
                      <td>
                        <select
                          value={ln.unitCode}
                          onChange={e => {
                            const nextUnit = e.target.value
                            updateLine(idx, { unitCode: nextUnit })
                            if (ln.productCode) resolveLinePricing(idx, ln.productCode, nextUnit, editing.areaCode || 'ALL', editing.customerGrpCode || 'ALL')
                          }}
                        >
                          {Array.from(new Set([ln.unitCode, ...unitChoices].filter(Boolean))).map(u => (
                            <option key={u} value={u}>{u}</option>
                          ))}
                        </select>
                      </td>
                      <td>
                        <input type="number" min="0.001" step="1" className="right" value={ln.qty} onChange={e => updateLine(idx, { qty: e.target.value })} />
                      </td>
                      <td>
                        <input type="number" min="0" className="right" value={ln.unitPrice} onChange={e => updateLine(idx, { unitPrice: e.target.value })} />
                      </td>
                      <td>
                        <input type="number" min="0" className="right" value={ln.discountAmount} onChange={e => updateLine(idx, { discountAmount: e.target.value })} />
                      </td>
                      <td>
                        <select value={ln.vatRate} onChange={e => updateLine(idx, { vatRate: Number(e.target.value) })}>
                          <option value={10}>10%</option>
                          <option value={8}>8%</option>
                          <option value={5}>5%</option>
                          <option value={0}>0%</option>
                        </select>
                      </td>
                      <td className="right tnum" style={{ fontWeight: 700, whiteSpace: 'nowrap' }}>{fmtMoney(ln.lineTotal)}</td>
                      <td className="center">
                        <button type="button" className="btn gray xs" onClick={() => removeLine(idx)} title="Xóa dòng">×</button>
                      </td>
                    </tr>
                  )
                })}
                {(editing.items || []).length === 0 && (
                  <tr>
                    <td colSpan={10} className="muted center" style={{ padding: 20 }}>
                      Chưa có dòng sản phẩm nào. Nhấn <b>+ Chọn nhiều SKU</b> để thêm hàng hóa và tự động áp bảng giá quy cách.
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>

          <div className="form-grid-3" style={{ marginTop: 12 }}>
            <Field label="Chiết khấu thêm toàn đơn (VNĐ)">
              <input type="number" min="0" value={editing.headerDiscountAmount ?? 0} onChange={e => setEditing({ ...editing, headerDiscountAmount: e.target.value })} />
            </Field>
            <Field label="Số tiền đã thanh toán (VNĐ)">
              <input type="number" min="0" value={editing.totalValPaid} onChange={e => setEditing({ ...editing, totalValPaid: e.target.value })} />
            </Field>
            <Field label="Ghi chú đơn hàng">
              <input value={editing.remark || ''} onChange={e => setEditing({ ...editing, remark: e.target.value })} placeholder="Ghi chú giao nhận / công nợ…" />
            </Field>
          </div>
        </Modal>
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
            setEditing(prev => ({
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
          columns={[
            { label: 'Mã', key: 'areaCode', mono: true },
            { label: 'Cây địa bàn', key: 'hlevelTitle' }
          ]}
          onPick={a => {
            setEditing(prev => ({ ...prev, areaCode: a.areaCode, areaName: a.areaName }))
            setPicker(null)
          }}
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
          onPickMany={async (chosen) => {
            setPicker(null)
            await addProductsToPo(chosen)
          }}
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
            updateLine(targetIdx, {
              productCode: p.code,
              productName: p.name,
              unitCode: p.uom || 'cái',
              unitPrice: Number(p.salePrice) || 0
            })
            await resolveLinePricing(targetIdx, p.code, p.uom || 'cái', editing?.areaCode || 'ALL', editing?.customerGrpCode || 'ALL')
          }}
          onClose={() => setPicker(null)}
        />
      )}
    </>
  )
}
