import React, { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, fmtMoney, fmtDate } from '../api'
import { Flash, OrderStatusBadge, ProductTypeBadge } from '../components/UiKit'

export default function DashboardPage() {
  const nav = useNavigate()
  const [dash, setDash] = useState(null)
  const [cache, setCache] = useState('')
  const [products, setProducts] = useState([])
  const [customers, setCustomers] = useState([])
  const [orders, setOrders] = useState({ items: [], count: 0, totals: {} })
  const [areas, setAreas] = useState([])
  const [err, setErr] = useState('')
  const [catalogCode, setCatalogCode] = useState('PT-LOC-DAU')
  const [catalogData, setCatalogData] = useState(null)

  const load = async () => {
    setErr('')
    try {
      const [dRes, pRes, cRes, oRes, aRes] = await Promise.all([
        api.dashboard(),
        api.products(),
        api.customers(),
        api.orderPos(),
        api.areas()
      ])
      setDash(dRes.data)
      setCache(dRes.cache || '')
      setProducts(pRes.data || [])
      setCustomers(cRes.data || [])
      setOrders(oRes.data || { items: [], count: 0, totals: {} })
      setAreas(aRes.data || [])
    } catch (e) {
      setErr(e.message)
    }
  }

  useEffect(() => { load() }, [])

  const inspectCatalog = async (code) => {
    try {
      const r = await api.publicProduct(code || catalogCode)
      setCatalogData(r.data)
    } catch (e) {
      setCatalogData({ error: e.message })
    }
  }

  if (!dash && !err) return <p className="muted">Đang tải dữ liệu tổng quan MiniPIM…</p>

  const maxGrp = Math.max(1, ...(dash?.byGroup || []).map(g => g.count))
  const byType = ['PRODUCT', 'SERVICE', 'COMBO'].map(t => ({
    type: t,
    count: products.filter(p => (p.productType || 'PRODUCT') === t).length
  }))

  return (
    <>
      <div className="toolbar">
        <h1 style={{ margin: 0 }}>Tổng quan Master Data (MiniPIM)</h1>
        {cache && <span className="pill">Redis/Memory Cache: {cache}</span>}
        <div className="sp" />
        <button className="btn ghost sm" onClick={load}>Làm mới</button>
        <button className="btn sm" onClick={() => nav('/products')}>+ Quản lý sản phẩm</button>
      </div>

      {err && <Flash msg={{ ok: false, text: err }} />}

      <div className="grid kpis" style={{ marginBottom: 18 }}>
        <div className="kpi accent">
          <div className="v">{dash?.products ?? products.length}</div>
          <div className="l">Tổng sản phẩm (Mst_Product)</div>
        </div>
        <div className="kpi ok">
          <div className="v">{dash?.active ?? 0}</div>
          <div className="l">Đang kinh doanh</div>
        </div>
        <div className="kpi info">
          <div className="v">{dash?.groups ?? 0}</div>
          <div className="l">Nhóm sản phẩm</div>
        </div>
        <div className="kpi warn">
          <div className="v">{dash?.withBom ?? 0}</div>
          <div className="l">Có định mức (BOM)</div>
        </div>
        <div className="kpi">
          <div className="v">{customers.length}</div>
          <div className="l">Khách hàng / Đối tác</div>
        </div>
        <div className="kpi">
          <div className="v">{orders.count ?? 0}</div>
          <div className="l">Đơn đặt hàng đại lý (PO)</div>
        </div>
        <div className="kpi">
          <div className="v">{areas.length}</div>
          <div className="l">Địa bàn / Khu vực</div>
        </div>
      </div>

      <div className="split-2">
        <div className="card funnel">
          <h2>Phân bổ sản phẩm theo nhóm</h2>
          {(dash?.byGroup || []).length === 0 ? (
            <p className="muted">Chưa có dữ liệu nhóm.</p>
          ) : (
            dash.byGroup.map((g, i) => (
              <div className="bar" key={i}>
                <div className="lbl" title={g.group}>{g.group}</div>
                <div className="track"><div className="fill" style={{ width: `${(g.count / maxGrp) * 100}%` }} /></div>
                <div className="n">{g.count}</div>
              </div>
            ))
          )}
          <div className="section-t">Phân loại hàng hóa</div>
          <div className="row">
            {byType.map(bt => (
              <div key={bt.type} className="card" style={{ margin: 0, padding: '10px 12px', textAlign: 'center' }}>
                <ProductTypeBadge type={bt.type} />
                <div style={{ fontSize: 20, fontWeight: 700, marginTop: 6 }}>{bt.count}</div>
              </div>
            ))}
          </div>
        </div>

        <div className="card">
          <div className="toolbar" style={{ marginBottom: 8 }}>
            <h2 style={{ margin: 0 }}>Đơn hàng đại lý gần đây (PO)</h2>
            <div className="sp" />
            <button className="btn ghost sm" onClick={() => nav('/orders')}>Xem tất cả</button>
          </div>
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Số PO</th>
                  <th>Đại lý</th>
                  <th className="right">Giá trị sau CK</th>
                  <th>Trạng thái</th>
                </tr>
              </thead>
              <tbody>
                {(orders.items || []).slice(0, 5).map(o => (
                  <tr key={o.id}>
                    <td className="mono">{o.orderPoNo}</td>
                    <td>{o.dealerSubName || o.dealerCode || '—'}</td>
                    <td className="right">{fmtMoney(o.totalPriceAfterDiscount)}</td>
                    <td><OrderStatusBadge status={o.ordStatus} /></td>
                  </tr>
                ))}
                {(orders.items || []).length === 0 && (
                  <tr><td colSpan={4} className="muted center">Chưa có đơn hàng PO.</td></tr>
                )}
              </tbody>
            </table>
          </div>
          <div style={{ marginTop: 10, fontSize: 12.5 }} className="muted">
            Tổng thanh toán sau CK: <b>{fmtMoney(orders.totals?.ttotalPriceAfterDiscount)}</b> · Còn phải thu: <b>{fmtMoney(orders.totals?.ttotalValRemain)}</b>
          </div>
        </div>
      </div>

      <div className="card">
        <div className="toolbar" style={{ marginBottom: 8 }}>
          <h2 style={{ margin: 0 }}>Tra cứu Public Catalog API (cấp cho DMS / WMS / Stamp)</h2>
          <div className="sp" />
          <input
            style={{ maxWidth: 220 }}
            value={catalogCode}
            onChange={e => setCatalogCode(e.target.value)}
            placeholder="Nhập mã SP (VD: PT-LOC-DAU)"
          />
          <button className="btn sm" onClick={() => inspectCatalog(catalogCode)}>Kiểm tra API /api/products/{catalogCode}</button>
        </div>
        {catalogData && (
          <pre style={{ background: '#0f172a', color: '#e2e8f0', padding: 12, borderRadius: 8, overflowX: 'auto', fontSize: 12.5, margin: 0 }}>
            {JSON.stringify(catalogData, null, 2)}
          </pre>
        )}
      </div>
    </>
  )
}
