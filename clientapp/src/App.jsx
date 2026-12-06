/**
 * App.jsx — Khung ứng dụng ProductCenter PIM Pro (Emerald Catalog Enterprise Shell).
 * Cung cấp Sidebar phân nhóm icon SVG sắc nét, Topbar cố định kèm Breadcrumb động,
 * phím tắt Ctrl+K Command Palette và định tuyến toàn bộ 100% phân hệ 2019.4.ProductCenter.
 */
import React, { useEffect, useMemo, useState } from 'react'
import { NavLink, Outlet, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { getOrgName } from './api'
import { CommandPalette, Icon } from './components/EnterprisePrimitives'
import DashboardPage from './pages/DashboardPage'
import ProductsPage from './pages/ProductsPage'
import ProductHierarchyPage from './pages/ProductHierarchyPage'
import GroupsImportPage from './pages/GroupsImportPage'
import CustomersPage from './pages/CustomersPage'
import OrderPosPage from './pages/OrderPosPage'
import MasterDataPage from './pages/MasterDataPage'
import MediaManagerPage from './pages/MediaManagerPage'
import SystemPortalPage from './pages/SystemPortalPage'

const NAV_GROUPS = [
  {
    title: 'Điều hành & Catalog',
    items: [
      { to: '/', label: 'Tổng quan PIM', icon: 'dashboard', end: true, keywords: 'dashboard kpi tong quan bieu do' },
      { to: '/products', label: 'Danh mục Hàng hóa', icon: 'package', keywords: 'san pham hang hoa sku gia mst_product' },
      { to: '/hierarchy', label: 'Phân cấp L2PRD & BOM', icon: 'layers', keywords: 'bom dinh muc l2prd loaddata ky thuat' },
      { to: '/groups', label: 'Nhóm hàng & Bulk Import', icon: 'warehouse', keywords: 'nhom import hang loat tenant catalog' }
    ]
  },
  {
    title: 'Khách hàng & Đơn PO',
    items: [
      { to: '/customers', label: 'Khách hàng & Đối tác', icon: 'users', keywords: 'khach hang dai ly ncc mst_customer' },
      { to: '/orders', label: 'Đơn đặt hàng (OrderPO)', icon: 'order', keywords: 'don hang po duyet cong no' }
    ]
  },
  {
    title: 'Danh mục & Hạ tầng',
    items: [
      { to: '/master-data', label: 'Địa bàn & Địa giới', icon: 'globe', keywords: 'khu vuc tinh quan phuong giay to truong dong' },
      { to: '/media', label: 'Kho Media & CKFinder', icon: 'image', keywords: 'ckfinder connector standalone popup popups upload anh file' },
      { to: '/portal', label: 'Hệ thống & Biz API Portal', icon: 'code', keywords: 'about contact biz web api explorer swagger' }
    ]
  }
]

/**
 * Bố cục khung chính (Sidebar + Sticky Topbar + Breadcrumb + Command Palette).
 * @param {{ orgTick: number }} props
 */
function Layout({ orgTick }) {
  const [navQuery, setNavQuery] = useState('')
  const [cmdOpen, setCmdOpen] = useState(false)
  const loc = useLocation()
  const navigate = useNavigate()

  useEffect(() => {
    const onKeyDown = (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault()
        setCmdOpen(prev => !prev)
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [])

  const filteredGroups = useMemo(() => {
    const q = navQuery.trim().toLowerCase()
    if (!q) return NAV_GROUPS
    return NAV_GROUPS.map(g => ({
      ...g,
      items: g.items.filter(it => it.label.toLowerCase().includes(q) || it.keywords.includes(q))
    })).filter(g => g.items.length > 0)
  }, [navQuery])

  const flatCommands = useMemo(() => {
    const list = []
    NAV_GROUPS.forEach(g => {
      g.items.forEach(it => {
        list.push({ label: it.label, group: g.title, path: it.to })
      })
    })
    return list
  }, [])

  const { groupTitle, pageTitle } = useMemo(() => {
    for (const g of NAV_GROUPS) {
      const hit = g.items.find(it => it.end ? loc.pathname === it.to : loc.pathname.startsWith(it.to))
      if (hit) return { groupTitle: g.title, pageTitle: hit.label }
    }
    return { groupTitle: 'ProductCenter PIM Pro', pageTitle: 'Tổng quan PIM' }
  }, [loc.pathname])

  const orgName = getOrgName()

  return (
    <div className="app-shell">
      <aside className="sidebar">
        <div className="sidebar-brand">
          <div className="brand-mark">P</div>
          <div className="brand-info">
            <div className="brand-title">ProductCenter PIM Pro</div>
            <div className="brand-sub">Enterprise Catalog · idocNet</div>
          </div>
        </div>

        <div className="sidebar-search">
          <input
            placeholder="Lọc nhanh menu…"
            value={navQuery}
            onChange={e => setNavQuery(e.target.value)}
          />
        </div>

        <nav className="sidebar-nav">
          {filteredGroups.map(g => (
            <div className="nav-group" key={g.title}>
              <div className="nav-group-btn"><span>{g.title}</span></div>
              {g.items.map(it => (
                <NavLink
                  key={it.to}
                  to={it.to}
                  end={it.end}
                  className={({ isActive }) => `nav-link${isActive ? ' active' : ''}`}
                >
                  <Icon name={it.icon} size={16} />
                  <span>{it.label}</span>
                </NavLink>
              ))}
            </div>
          ))}
        </nav>

        <div className="sidebar-footer" key={orgTick}>
          <div>
            <div>Tenant: <b style={{ color: '#f8fafc' }}>{orgName}</b></div>
            <div style={{ color: 'var(--sidebar-muted)', fontSize: 11 }}>100% 1:1 ProductCenter</div>
          </div>
          <span className="badge primary" style={{ fontSize: 10 }}>PRO</span>
        </div>
      </aside>

      <div className="main-area">
        <header className="topbar">
          <div className="topbar-left">
            <div className="breadcrumb">
              <span>ProductCenter PIM Pro</span>
              <span>›</span>
              <span>{groupTitle}</span>
              <span>›</span>
              <strong>{pageTitle}</strong>
            </div>
          </div>
          <div className="topbar-right">
            <button type="button" className="cmd-trigger" onClick={() => setCmdOpen(true)}>
              <Icon name="search" size={14} />
              <span>Tìm nhanh phân hệ…</span>
              <span className="kbd">Ctrl+K</span>
            </button>
            <span className="pill">Tổ chức: {orgName}</span>
            <a href="/Mst_Product/BindDataMst_Product" className="btn ghost sm" target="_blank" rel="noreferrer">MVC Legacy</a>
          </div>
        </header>

        <main className="content-body">
          <Outlet />
        </main>
      </div>

      <CommandPalette
        open={cmdOpen}
        onClose={() => setCmdOpen(false)}
        items={flatCommands}
        onNavigate={(path) => navigate(path)}
      />
    </div>
  )
}

/**
 * Thành phần gốc định tuyến toàn bộ ứng dụng ProductCenter PIM Pro.
 */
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
        <Route path="media" element={<MediaManagerPage />} />
        <Route path="portal" element={<SystemPortalPage />} />
      </Route>
    </Routes>
  )
}
