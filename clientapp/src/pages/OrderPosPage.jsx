import React, { useEffect, useMemo, useState } from 'react'
import { api, fmtMoney } from '../api'
import { Field, Flash, Modal, OrderStatusBadge, Pagination, PopupPickerModal } from '../components/UiKit'

const EMPTY_PO = () => ({
  id: 0,
  orderPoNo: '',
  areaCode: '',
  areaName: '',
  dealerCode: '',
  dealerSubName: '',
  customerCode: '',
  productCode: '',
  productName: '',
  totalValOrdActual: 0,
  totalValDiscountActual: 0,
  totalValPaid: 0,
  ordStatus: 'PENDING',
  orderDate: new Date().toISOString().slice(0, 10),
  remark: ''
})

export default function OrderPosPage() {
  const [data, setData] = useState({ items: [], count: 0, totals: {} })
  const [areas, setAreas] = useState([])
  const [customers, setCustomers] = useState([])
  const [products, setProducts] = useState([])
  const [msg, setMsg] = useState(null)

  const [q, setQ] = useState('')
  const [areaCode, setAreaCode] = useState('')
  const [ordStatus, setOrdStatus] = useState('')
  const [page, setPage] = useState(1)
  const pageSize = 10

  const [editing, setEditing] = useState(null)
  const [picker, setPicker] = useState(null) // 'area' | 'dealer' | 'product'

  const load = async () => {
    try {
      const r = await api.orderPos({ q: q.trim(), areaCode, ordStatus })
      setData(r.data || { items: [], count: 0, totals: {} })
      setPage(1)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  useEffect(() => {
    load()
    api.areas().then(r => setAreas(r.data || []))
    api.customers().then(r => setCustomers(r.data || []))
    api.products().then(r => setProducts(r.data || []))
  }, [])

  const items = data.items || []
  const paged = useMemo(() => items.slice((page - 1) * pageSize, page * pageSize), [items, page])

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

  const savePo = async () => {
    try {
      await api.saveOrderPo({
        ...editing,
        totalValOrdActual: Number(editing.totalValOrdActual) || 0,
        totalValDiscountActual: Number(editing.totalValDiscountActual) || 0,
        totalValPaid: Number(editing.totalValPaid) || 0
      })
      setMsg({ ok: true, text: `Đã lưu đơn đặt hàng "${editing.orderPoNo}"!` })
      setEditing(null)
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const afterDiscountPreview = editing ? (Number(editing.totalValOrdActual) || 0) - (Number(editing.totalValDiscountActual) || 0) : 0
  const remainPreview = editing ? Math.round(afterDiscountPreview - (Number(editing.totalValPaid) || 0)) : 0

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Đơn đặt hàng Đại lý (Ord_Ord_OrderPO)</h1>
          <div className="muted" style={{ fontSize: 12 }}>port 1:1 BindDataOrd_Ord_OrderPO.cshtml — Duyệt đơn, thanh toán & công nợ PO</div>
        </div>
        <div className="sp" />
        <button className="btn" onClick={() => setEditing(EMPTY_PO())}>+ Lập đơn PO</button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="grid kpis" style={{ marginBottom: 14 }}>
        <div className="kpi"><div className="v">{data.count || 0}</div><div className="l">Số đơn PO</div></div>
        <div className="kpi accent"><div className="v">{fmtMoney(data.totals?.ttotalValOrdActual)}</div><div className="l">Tổng tiền thực tế</div></div>
        <div className="kpi warn"><div className="v">{fmtMoney(data.totals?.ttotalValDiscountActual)}</div><div className="l">Chiết khấu</div></div>
        <div className="kpi info"><div className="v">{fmtMoney(data.totals?.ttotalPriceAfterDiscount)}</div><div className="l">TT sau chiết khấu</div></div>
        <div className="kpi ok"><div className="v">{fmtMoney(data.totals?.ttotalValPaid)}</div><div className="l">Đã thanh toán</div></div>
        <div className="kpi"><div className="v">{fmtMoney(data.totals?.ttotalValRemain)}</div><div className="l">Còn phải thu</div></div>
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
              <option value="PENDING">PENDING — Chờ duyệt</option>
              <option value="APPROVE">APPROVE — Đã duyệt</option>
              <option value="DELIVERY">DELIVERY — Đang giao</option>
              <option value="FINISH">FINISH — Hoàn thành</option>
              <option value="CANCEL">CANCEL — Đã hủy</option>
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
                <th>Sản phẩm chính</th>
                <th className="right">Tổng sau CK</th>
                <th className="right">Đã trả</th>
                <th className="right">Còn lại</th>
                <th>Trạng thái</th>
                <th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {paged.map(o => (
                <tr key={o.id}>
                  <td className="mono" style={{ fontWeight: 700 }}>{o.orderPoNo}</td>
                  <td>{o.orderDate || '—'}</td>
                  <td>{o.areaName || o.areaCode || '—'}</td>
                  <td>
                    <div style={{ fontWeight: 600 }}>{o.dealerSubName || o.dealerCode || '—'}</div>
                    {o.dealerCode && <div className="muted mono" style={{ fontSize: 11 }}>{o.dealerCode}</div>}
                  </td>
                  <td>{o.productName || o.productCode || '—'}</td>
                  <td className="right" style={{ fontWeight: 600 }}>{fmtMoney(o.totalPriceAfterDiscount)}</td>
                  <td className="right">{fmtMoney(o.totalValPaid)}</td>
                  <td className="right">{fmtMoney(o.totalValRemain)}</td>
                  <td><OrderStatusBadge status={o.ordStatus} /></td>
                  <td className="right" style={{ whiteSpace: 'nowrap' }}>
                    {o.ordStatus === 'PENDING' && <button className="btn success sm" onClick={() => approve(o.id)}>Duyệt</button>}{' '}
                    {o.ordStatus === 'APPROVE' && <button className="btn sm" onClick={() => changeStatus(o.id, 'DELIVERY')}>Giao hàng</button>}{' '}
                    {o.ordStatus === 'DELIVERY' && <button className="btn success sm" onClick={() => changeStatus(o.id, 'FINISH')}>Hoàn thành</button>}{' '}
                    <button className="btn ghost sm" onClick={() => setEditing({ ...o })}>Sửa</button>{' '}
                    {(o.ordStatus === 'PENDING' || o.ordStatus === 'CANCEL') && (
                      <button className="btn gray sm" onClick={() => removePo(o.id)}>Xóa</button>
                    )}
                  </td>
                </tr>
              ))}
              {paged.length === 0 && <tr><td colSpan={10} className="muted center" style={{ padding: 24 }}>Không có đơn đặt hàng PO.</td></tr>}
            </tbody>
          </table>
        </div>
        <Pagination total={items.length} page={page} pageSize={pageSize} onPageChange={setPage} />
      </div>

      {editing && (
        <Modal
          title={editing.id ? `Cập nhật đơn PO: ${editing.orderPoNo}` : 'Lập đơn đặt hàng đại lý (PO)'}
          onClose={() => setEditing(null)}
          wide
          footer={
            <>
              <button className="btn gray" onClick={() => setEditing(null)}>Đóng</button>
              <button className="btn" onClick={savePo}>Lưu đơn PO</button>
            </>
          }
        >
          <div className="form-grid-3">
            <Field label="Số đơn hàng (OrderPONo) *"><input value={editing.orderPoNo} onChange={e => setEditing({ ...editing, orderPoNo: e.target.value })} placeholder="VD: PO-2026-0099" /></Field>
            <Field label="Ngày lập đơn"><input type="date" value={editing.orderDate || ''} onChange={e => setEditing({ ...editing, orderDate: e.target.value })} /></Field>
            <Field label="Trạng thái">
              <select value={editing.ordStatus} onChange={e => setEditing({ ...editing, ordStatus: e.target.value })}>
                <option value="PENDING">PENDING (Chờ duyệt)</option>
                <option value="APPROVE">APPROVE (Đã duyệt)</option>
                <option value="DELIVERY">DELIVERY (Đang giao)</option>
                <option value="FINISH">FINISH (Hoàn thành)</option>
                <option value="CANCEL">CANCEL (Đã hủy)</option>
              </select>
            </Field>
          </div>

          <div className="form-grid-2" style={{ marginTop: 10 }}>
            <Field label="Đại lý / Khách hàng (DealerCode)">
              <div className="input-group">
                <input value={editing.dealerCode ? `${editing.dealerCode} — ${editing.dealerSubName || ''}` : ''} readOnly placeholder="Chọn đại lý…" />
                <button type="button" className="btn ghost sm" onClick={() => setPicker('dealer')}>Chọn…</button>
              </div>
            </Field>
            <Field label="Khu vực (AreaCode)">
              <div className="input-group">
                <input value={editing.areaCode ? `${editing.areaCode} — ${editing.areaName || ''}` : ''} readOnly placeholder="Chọn khu vực…" />
                <button type="button" className="btn ghost sm" onClick={() => setPicker('area')}>Chọn…</button>
              </div>
            </Field>
          </div>

          <div className="form-grid-2" style={{ marginTop: 10 }}>
            <Field label="Hàng hóa chính (ProductCode)">
              <div className="input-group">
                <input value={editing.productCode || ''} onChange={e => setEditing({ ...editing, productCode: e.target.value })} placeholder="Mã SP" />
                <button type="button" className="btn ghost sm" onClick={() => setPicker('product')}>Chọn…</button>
              </div>
            </Field>
            <Field label="Tên hàng hóa / Tóm tắt đơn">
              <input value={editing.productName || ''} onChange={e => setEditing({ ...editing, productName: e.target.value })} />
            </Field>
          </div>

          <div className="form-grid-3" style={{ marginTop: 10 }}>
            <Field label="Tổng tiền thực tế"><input type="number" min="0" value={editing.totalValOrdActual} onChange={e => setEditing({ ...editing, totalValOrdActual: e.target.value })} /></Field>
            <Field label="Tiền chiết khấu"><input type="number" min="0" value={editing.totalValDiscountActual} onChange={e => setEditing({ ...editing, totalValDiscountActual: e.target.value })} /></Field>
            <Field label="Đã thanh toán"><input type="number" min="0" value={editing.totalValPaid} onChange={e => setEditing({ ...editing, totalValPaid: e.target.value })} /></Field>
          </div>

          <div className="row" style={{ marginTop: 10 }}>
            <span className="pill">Sau CK: <b>{fmtMoney(afterDiscountPreview)}</b></span>
            <span className="pill">Còn lại: <b>{fmtMoney(remainPreview)}</b></span>
          </div>

          <div style={{ marginTop: 10 }}>
            <Field label="Ghi chú"><textarea rows={2} value={editing.remark || ''} onChange={e => setEditing({ ...editing, remark: e.target.value })} /></Field>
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
            { label: 'Khu vực', key: 'areaName' }
          ]}
          onPick={d => {
            setEditing(prev => ({
              ...prev,
              dealerCode: d.customerCode,
              dealerSubName: d.customerName,
              customerCode: d.customerCode,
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
          title="Chọn Khu vực"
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

      {picker === 'product' && (
        <PopupPickerModal
          title="Chọn Hàng hóa cho đơn PO"
          rows={products}
          rowKey={r => r.code}
          columns={[
            { label: 'Mã hàng', key: 'code', mono: true },
            { label: 'Tên hàng hóa', key: 'name' },
            { label: 'Giá bán', right: true, render: r => fmtMoney(r.salePrice) }
          ]}
          onPick={p => {
            setEditing(prev => ({ ...prev, productCode: p.code, productName: p.name }))
            setPicker(null)
          }}
          onClose={() => setPicker(null)}
        />
      )}
    </>
  )
}
