/**
 * DashboardPage.jsx — Bảng điều hành tổng quan ProductCenter PIM Pro.
 * Hiển thị KPI doanh nghiệp, biểu đồ cột sản phẩm theo nhóm (EnterpriseBarChart),
 * biểu đồ Donut cơ cấu ROOT/BASE/L2PRD/COMBO/BOM (EnterpriseDonutChart),
 * danh sách đơn hàng PO gần đây và trình kiểm tra Public Catalog API.
 */
import React, { useEffect, useMemo, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, fmtMoney } from '../api'
import { Flash, OrderStatusBadge } from '../components/UiKit'
import { EnterpriseBarChart, EnterpriseDonutChart, Icon } from '../components/EnterprisePrimitives'

/**
 * Trang Tổng quan Điều hành PIM (Executive Dashboard).
 */
export default function DashboardPage() {
  const nav = useNavigate()
  const [dash, setDash] = useState(null)
  const [cache, setCache] = useState('')
  const [products, setProducts] = useState([])
  const [customers, setCustomers] = useState([])
  const [orders, setOrders] = useState({ items: [], count: 0, totals: {} })
  const [areas, setAreas] = useState([])
  const [mediaCount, setMediaCount] = useState(0)
  const [err, setErr] = useState('')
  const [catalogCode, setCatalogCode] = useState('PT-LOC-DAU')
  const [catalogData, setCatalogData] = useState(null)

  const load = async () => {
    setErr('')
    try {
      const [dRes, pRes, cRes, oRes, aRes, mRes] = await Promise.all([
        api.dashboard(),
        api.products(),
        api.customers(),
        api.orderPos(),
        api.areas(),
        api.mediaList({ includeFolders: false })
      ])
      setDash(dRes.data)
      setCache(dRes.cache || '')
      setProducts(pRes.data || [])
      setCustomers(cRes.data || [])
      setOrders(oRes.data || { items: [], count: 0, totals: {} })
      setAreas(aRes.data || [])
      setMediaCount(mRes.data?.count || (mRes.data?.items || []).length || 0)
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

  // Dữ liệu biểu đồ cột: Sản phẩm theo nhóm hàng
  const groupBarData = useMemo(() => {
    const map = new Map()
    products.forEach(p => {
      const g = p.group || 'Chưa phân nhóm'
      map.set(g, (map.get(g) || 0) + 1)
    })
    const palette = ['#059669', '#10b981', '#0284c7', '#0d9488', '#d97706', '#6366f1', '#14b8a6', '#0f766e']
    return Array.from(map.entries())
      .sort((a, b) => b[1] - a[1])
      .slice(0, 8)
      .map(([label, value], i) => ({ label, value, color: palette[i % palette.length] }))
  }, [products])

  // Dữ liệu biểu đồ Donut: Cơ cấu ROOT / BASE / L2PRD / COMBO / BOM
  const structureSlices = useMemo(() => {
    const rootCount = products.filter(p => (p.productLevelSys || 'ROOTPRD') === 'ROOTPRD' && p.productType !== 'COMBO').length
    const baseCount = products.filter(p => p.productLevelSys === 'BASEPRD').length
    const l2Count = products.reduce((sum, p) => sum + (p.unitsCount ?? (p.units || []).length ?? 0), 0)
    const comboCount = products.filter(p => p.productType === 'COMBO').length
    const bomCount = dash?.withBom ?? products.filter(p => (p.bomCount ?? 0) > 0).length
    return [
      { label: 'ROOT (ROOTPRD)', value: rootCount, color: '#059669' },
      { label: 'BASE (BASEPRD)', value: baseCount, color: '#0284c7' },
      { label: 'L2PRD (ĐVT phụ)', value: l2Count, color: '#10b981' },
      { label: 'COMBO (Gói)', value: comboCount, color: '#d97706' },
      { label: 'BOM (Có định mức)', value: bomCount, color: '#6366f1' }
    ]
  }, [products, dash])

  if (!dash && !err) return <p className="muted">Đang tải dữ liệu tổng quan ProductCenter PIM Pro…</p>

  const activePct = (dash?.products || products.length) > 0
    ? Math.round(((dash?.active ?? 0) / (dash?.products ?? products.length)) * 100)
    : 0

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Bảng điều hành Master Data (ProductCenter PIM Pro)</h1>
          <div className="muted">port 1:1 2019.4.ProductCenter · Quản trị tập trung SKU, L2PRD, BOM, Khách hàng &amp; OrderPO</div>
        </div>
        <div className="sp" />
        {cache && <span className="pill">Cache: {cache}</span>}
        <button className="btn ghost sm" onClick={load}><Icon name="refresh" size={14} /> Làm mới</button>
        <button className="btn sm" onClick={() => nav('/products')}><Icon name="plus" size={14} /> Quản lý hàng hóa</button>
      </div>

      {err && <Flash msg={{ ok: false, text: err }} />}

      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Tổng hàng hóa (Mst_Product)</span>
            <span className="kpi-icon"><Icon name="package" /></span>
          </div>
          <div className="kpi-val">{dash?.products ?? products.length}</div>
          <div className="kpi-sub">
            <span>Đang kinh doanh: <b>{dash?.active ?? 0}</b></span>
            <span className="delta-up">{activePct}% Active</span>
          </div>
        </div>

        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Nhóm &amp; Định mức BOM</span>
            <span className="kpi-icon"><Icon name="layers" /></span>
          </div>
          <div className="kpi-val">{dash?.groups ?? 0}</div>
          <div className="kpi-sub">
            <span>Sản phẩm có BOM: <b>{dash?.withBom ?? 0}</b></span>
            <span className="pill">100% 1:1</span>
          </div>
        </div>

        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Khách hàng &amp; Đối tác</span>
            <span className="kpi-icon"><Icon name="users" /></span>
          </div>
          <div className="kpi-val">{customers.length}</div>
          <div className="kpi-sub">
            <span>Địa bàn hoạt động: <b>{areas.length}</b></span>
            <span className="delta-up">3 miền</span>
          </div>
        </div>

        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Đơn đặt hàng đại lý (PO)</span>
            <span className="kpi-icon"><Icon name="order" /></span>
          </div>
          <div className="kpi-val">{orders.count ?? 0}</div>
          <div className="kpi-sub">
            <span>Sau CK: <b>{fmtMoney(orders.totals?.ttotalPriceAfterDiscount)}</b></span>
            <button type="button" className="btn xs ghost" onClick={() => nav('/orders')}>Chi tiết</button>
          </div>
        </div>

        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Kho Media CKFinder</span>
            <span className="kpi-icon"><Icon name="image" /></span>
          </div>
          <div className="kpi-val">{mediaCount}</div>
          <div className="kpi-sub">
            <span>Ảnh &amp; Tài liệu kỹ thuật</span>
            <button type="button" className="btn xs ghost" onClick={() => nav('/media')}>Mở kho</button>
          </div>
        </div>
      </div>

      <div className="charts-grid">
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <div>
              <h2 className="card-title">Phân bổ sản phẩm theo Nhóm hàng</h2>
              <div className="muted">Số lượng SKU chuẩn hóa theo ProductGroup</div>
            </div>
            <button className="btn xs ghost" onClick={() => nav('/groups')}>Quản lý nhóm</button>
          </div>
          {groupBarData.length === 0 ? (
            <p className="muted">Chưa có dữ liệu nhóm sản phẩm.</p>
          ) : (
            <EnterpriseBarChart data={groupBarData} height={225} />
          )}
        </div>

        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <div>
              <h2 className="card-title">Cơ cấu phân cấp &amp; loại hàng</h2>
              <div className="muted">ROOTPRD · BASEPRD · L2PRD · COMBO · BOM</div>
            </div>
            <button className="btn xs ghost" onClick={() => nav('/hierarchy')}>Xem cây</button>
          </div>
          <EnterpriseDonutChart slices={structureSlices} centerLabel="Cấu trúc SP" />
        </div>
      </div>

      <div className="card" style={{ marginTop: 18 }}>
        <div className="card-header">
          <div>
            <h2 className="card-title">Đơn đặt hàng đại lý gần đây (Ord_Ord_OrderPO)</h2>
            <div className="muted">Tổng sau CK: <b>{fmtMoney(orders.totals?.ttotalPriceAfterDiscount)}</b> · Đã thu: <b>{fmtMoney(orders.totals?.ttotalValPaid)}</b> · Còn phải thu: <b>{fmtMoney(orders.totals?.ttotalValRemain)}</b></div>
          </div>
          <button className="btn ghost sm" onClick={() => nav('/orders')}>Quản lý tất cả đơn PO</button>
        </div>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Số PO</th>
                <th>Đại lý / Khách hàng</th>
                <th>Khu vực</th>
                <th>Sản phẩm đại diện</th>
                <th className="right">TT sau CK</th>
                <th className="right">Còn lại</th>
                <th>Trạng thái</th>
              </tr>
            </thead>
            <tbody>
              {(orders.items || []).slice(0, 6).map(o => (
                <tr key={o.id}>
                  <td className="mono"><b>{o.orderPoNo}</b></td>
                  <td>{o.dealerSubName || o.dealerCode || '—'}</td>
                  <td>{o.areaName || o.areaCode || '—'}</td>
                  <td>{o.productName || o.productCode || '—'}</td>
                  <td className="right tnum">{fmtMoney(o.totalPriceAfterDiscount)}</td>
                  <td className="right tnum">{fmtMoney(o.totalValRemain)}</td>
                  <td><OrderStatusBadge status={o.ordStatus} /></td>
                </tr>
              ))}
              {(orders.items || []).length === 0 && (
                <tr><td colSpan={7} className="muted center">Chưa có đơn hàng PO.</td></tr>
              )}
            </tbody>
          </table>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <div>
            <h2 className="card-title">Kiểm tra Public Catalog API (cấp cho MiniDMS / MiniWMS / MiniStamp)</h2>
            <div className="muted">Thử truy vấn nhanh chi tiết SKU chuẩn JSON</div>
          </div>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
            <input
              style={{ width: 210 }}
              value={catalogCode}
              onChange={e => setCatalogCode(e.target.value)}
              placeholder="Nhập mã SP (VD: PT-LOC-DAU)"
            />
            <button className="btn sm" onClick={() => inspectCatalog(catalogCode)}>Kiểm tra /api/products/{catalogCode}</button>
          </div>
        </div>
        {catalogData ? (
          <pre style={{ background: '#0f172a', color: '#e2e8f0', padding: 14, borderRadius: 10, overflowX: 'auto', fontSize: 12.5, margin: 0 }}>
            {JSON.stringify(catalogData, null, 2)}
          </pre>
        ) : (
          <div className="muted">Nhập mã sản phẩm bất kỳ và nhấn <b>Kiểm tra</b> để xem payload JSON chuẩn Public Catalog API.</div>
        )}
      </div>
    </>
  )
}
