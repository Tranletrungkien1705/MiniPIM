import React, { useEffect, useMemo, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, fmtMoney } from '../api'
import { Field, Flash, OrderStatusBadge, Pagination } from '../components/UiKit'
import { useVinaPageExport } from '../vinacore-ui/index.js'

export default function OrderPosPage() {
  const navigate = useNavigate()
  const [data, setData] = useState({ items: [], count: 0, totals: {} })
  const [areas, setAreas] = useState([])
  const [msg, setMsg] = useState(null)

  const [q, setQ] = useState('')
  const [areaCode, setAreaCode] = useState('')
  const [ordStatus, setOrdStatus] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)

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
  }, [])

  const items = data.items || []
  const paged = useMemo(() => items.slice((page - 1) * pageSize, page * pageSize), [items, page, pageSize])

  const approve = async (id) => {
    try {
      const r = await api.approveOrderPo(id)
      setMsg({ ok: true, text: r.data?.message || 'Đã duyệt đơn hàng PO!' })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const changeStatus = async (id, status) => {
    try {
      await api.changeOrderPoStatus(id, status)
      setMsg({ ok: true, text: `Đã chuyển trạng thái đơn sang ${status}!` })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const removePo = async (id) => {
    try {
      await api.deleteOrderPo(id)
      setMsg({ ok: true, text: 'Đã xóa đơn hàng PO!' })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  useVinaPageExport({
    title: 'Đơn đặt hàng Đại lý (PO)',
    onExportExcel: () => api.exportTableExcel({
      title: 'Danh sách Đơn đặt hàng Đại lý (PO)',
      fileName: 'MiniPIM-OrderPO.xlsx',
      headers: ['Số PO', 'Ngày lập', 'Khu vực', 'Đại lý', 'VAT', 'Sau CK', 'Đã trả', 'Còn lại', 'Trạng thái'],
      rows: items.map(o => [
        o.orderPoNo, o.orderDate || '', o.areaName || o.areaCode || '', o.dealerSubName || o.dealerCode || '',
        o.totalVatAmount ?? 0, o.totalPriceAfterDiscount ?? 0, o.totalValPaid ?? 0, o.totalValRemain ?? 0, o.ordStatus
      ])
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'DANH SÁCH ĐƠN ĐẶT HÀNG ĐẠI LÝ (PO)',
      fileName: 'MiniPIM-OrderPO.pdf',
      headers: ['Số PO', 'Ngày lập', 'Khu vực', 'Đại lý', 'Sau CK', 'Đã trả', 'Còn lại', 'Trạng thái'],
      rows: items.map(o => [
        o.orderPoNo, o.orderDate || '—', o.areaName || o.areaCode || '—', o.dealerSubName || o.dealerCode || '—',
        fmtMoney(o.totalPriceAfterDiscount), fmtMoney(o.totalValPaid), fmtMoney(o.totalValRemain), o.ordStatus
      ])
    })
  }, [items])

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Đơn đặt hàng Đại lý (PO)</h1>
          <div className="muted" style={{ fontSize: 12 }}>Quản lý đơn đặt hàng nhiều dòng SKU, tự động tính chiết khấu, thuế VAT, phê duyệt và công nợ đại lý</div>
        </div>
        <div className="sp" />
        <button className="btn" onClick={() => navigate('/order-pos/new')}>+ Lập đơn PO</button>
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

      <div className="card" style={{ padding: 0, overflow: 'hidden' }} data-no-row-detail="true">
        <div className="table-wrap">
          <table data-no-row-detail="true">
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
                <tr
                  key={o.id}
                  className="tr-click"
                  onClick={() => navigate(`/order-pos/${o.id}`)}
                  onDoubleClick={() => navigate(`/order-pos/${o.id}`)}
                  title="Nhấp để mở chi tiết đơn đặt hàng PO toàn trang"
                >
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
                    <button className="btn ghost sm" onClick={() => navigate(`/order-pos/${o.id}`)}>Chi tiết / Sửa</button>{' '}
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
    </>
  )
}
