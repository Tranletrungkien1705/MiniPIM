import React, { useMemo, useState } from 'react'
import { NavLink, Outlet, Route, Routes, useLocation } from 'react-router-dom'
import { getOrgName } from './api'
import DashboardPage from './pages/DashboardPage'
import ProductsPage from './pages/ProductsPage'
import ProductHierarchyPage from './pages/ProductHierarchyPage'
import GroupsImportPage from './pages/GroupsImportPage'
import CustomersPage from './pages/CustomersPage'
import OrderPosPage from './pages/OrderPosPage'
import MasterDataPage from './pages/MasterDataPage'

const NAV_GROUPS = [
  {
    title: 'Điều hành & Catalog',
    items: [
      { to: '/', label: 'Tổng quan PIM', icon: '📊', end: true, keywords: 'dashboard kpi tong quan' },
      { to: '/products', label: 'Hàng hóa (Mst_Product)', icon: '📦', keywords: 'san pham hang hoa sku gia' },
      { to: '/hierarchy', label: 'Phân cấp, BOM & Kỹ thuật', icon: '🧩', keywords: 'bom dinh muc l2prd loaddata ky thuat' },
      { to: '/groups', label: 'Nhóm hàng & Bulk Import', icon: '🗂️', keywords: 'nhom import hang loat tenant catalog' }
    ]
  },
  {
    title: 'Khách hàng & Đơn PO',
    items: [
      { to: '/customers', label: 'Khách hàng (Mst_Customer)', icon: '👥', keywords: 'khach hang dai ly ncc' },
      { to: '/orders', label: 'Đơn đặt hàng (OrderPO)', icon: '🧾', keywords: 'don hang po duyet cong no' }
    ]
  },
  {
    title: 'Danh mục nền (Master)',
    items: [
      { to: '/master-data', label: 'Địa bàn, Nhóm/Nguồn & Địa giới', icon: '🗺️', keywords: 'khu vuc tinh quan phuong giay to truong dong' }
    ]
  }
]

function Layout({ orgTick }) {
  const [navQuery, setNavQuery] = useState('')
  const loc = useLocation()

  const filteredGroups = useMemo(() => {
    const q = navQuery.trim().toLowerCase()
    if (!q) return NAV_GROUPS
    return NAV_GROUPS.map(g => ({
      ...g,
      items: g.items.filter(it => it.label.toLowerCase().includes(q) || it.keywords.includes(q))
    })).filter(g => g.items.length > 0)
  }, [navQuery])

  const currentTitle = useMemo(() => {
    for (const g of NAV_GROUPS) {
      const hit = g.items.find(it => it.end ? loc.pathname === it.to : loc.pathname.startsWith(it.to))
      if (hit) return hit.label
    }
    return 'MiniPIM'
  }, [loc.pathname])

  const orgName = getOrgName()

  return (
    <div className="shell">
      <aside className="sidebar">
        <div className="sb-brand">
          <div className="sb-logo">P</div>
          <div>
            <div className="sb-title">MiniPIM</div>
            <div className="sb-sub">Product Center Master</div>
          </div>
        </div>

        <div className="sb-search">
          <input
            placeholder="Tìm chức năng…"
            value={navQuery}
            onChange={e => setNavQuery(e.target.value)}
          />
        </div>

        {filteredGroups.map(g => (
          <div className="sb-group" key={g.title}>
            <div className="sb-group-title">{g.title}</div>
            {g.items.map(it => (
              <NavLink
                key={it.to}
                to={it.to}
                end={it.end}
                className={({ isActive }) => `sb-link${isActive ? ' active' : ''}`}
              >
                <span>{it.icon}</span>
                <span>{it.label}</span>
              </NavLink>
            ))}
          </div>
        ))}

        <div className="sb-foot" key={orgTick}>
          <div>Tenant: <b style={{ color: '#e2e8f0' }}>{orgName}</b></div>
          <div style={{ marginTop: 4 }}>React 18 SPA · ASP.NET Core 8</div>
        </div>
      </aside>

      <div className="main-col">
        <header className="topbar">
          <span className="topbar-title">{currentTitle}</span>
          <div className="sp" />
          <span className="pill">Tổ chức: {orgName}</span>
          <a href="/Mst_Product/BindDataMst_Product" className="btn ghost sm" target="_blank" rel="noreferrer">MVC Legacy</a>
        </header>
        <main className="wrap">
          <Outlet />
        </main>
      </div>
    </div>
  )
}

export default function App() {
  const [orgTick, setOrgTick] = useState(0)
  return (
    <Routes>
      <Route path="/" element={<Layout orgTick={orgTick} />}>
        <Route index element={<DashboardPage />} />
        <Route path="products" element={<ProductsPage />} />
        <Route path="hierarchy" element={<ProductHierarchyPage />} />
        <Route path="groups" element={<GroupsImportPage onOrgChanged={() => setOrgTick(t => t + 1)} />} />
        <Route path="customers" element={<CustomersPage />} />
        <Route path="orders" element={<OrderPosPage />} />
        <Route path="master-data" element={<MasterDataPage />} />
      </Route>
    </Routes>
  )
}
