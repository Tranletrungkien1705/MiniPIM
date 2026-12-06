/**
 * App.jsx — Khung ứng dụng MiniPIM theo chuẩn 2-level eCore+ Enterprise Layout.
 * - Top Navbar 56px (#059669 Emerald Product Catalog) gồm Brand + 5 tab phân hệ cấp 1 + Ctrl+K + Portal.
 * - Left Sub-Sidebar trắng sạch, thu gọn được, chỉ hiển thị các màn hình con thuộc phân hệ đang chọn.
 * - Giữ nguyên 100% route, API, CRUD và màn hình 2019.4.ProductCenter.
 */
import React, { useEffect, useMemo, useState } from 'react'
import { Link, Outlet, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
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

const MODULES = [
  {
    key: 'overview',
    label: 'Tổng quan',
    icon: 'dashboard',
    defaultTo: '/',
    items: [
      {
        to: '/',
        path: '/',
        label: 'Bảng điều hành PIM',
        icon: 'dashboard',
        end: true,
        keywords: 'dashboard kpi tong quan bieu do'
      },
      {
        to: '/portal?tab=about',
        path: '/portal',
        tabs: ['about'],
        label: 'Kiến trúc & Ma trận 1:1',
        icon: 'info',
        keywords: 'about gioi thieu kien truc ma tran 1:1'
      }
    ]
  },
  {
    key: 'catalog',
    label: 'Sản phẩm & SKU',
    icon: 'package',
    defaultTo: '/products',
    items: [
      {
        to: '/products',
        path: '/products',
        label: 'Danh mục Hàng hóa (SKU)',
        icon: 'package',
        end: true,
        keywords: 'san pham hang hoa sku gia mst_product'
      },
      {
        to: '/hierarchy?tab=tree',
        path: '/hierarchy',
        tabs: ['tree'],
        defaultForPath: true,
        label: 'Cây phân cấp & L2PRD',
        icon: 'layers',
        keywords: 'bom dinh muc l2prd loaddata cay phan cap don vi tinh'
      },
      {
        to: '/hierarchy?tab=bom',
        path: '/hierarchy',
        tabs: ['bom'],
        label: 'Định mức BOM & Thành phần',
        icon: 'wrench',
        keywords: 'bom dinh muc thanh phan getbom searchproduct'
      },
      {
        to: '/hierarchy?tab=other',
        path: '/hierarchy',
        tabs: ['other'],
        label: 'Thông số Kỹ thuật SP',
        icon: 'file',
        keywords: 'ky thuat thong tin khac productotherinformation'
      }
    ]
  },
  {
    key: 'taxonomy',
    label: 'Thuộc tính & Phân loại',
    icon: 'layers',
    defaultTo: '/groups?tab=groups',
    items: [
      {
        to: '/groups?tab=groups',
        path: '/groups',
        tabs: ['groups'],
        defaultForPath: true,
        label: 'Nhóm sản phẩm',
        icon: 'folder',
        keywords: 'nhom hang productgroup phan loai'
      },
      {
        to: '/groups?tab=import_groups',
        path: '/groups',
        tabs: ['import_groups', 'import_products'],
        label: 'Bulk Import Nhóm & SP',
        icon: 'warehouse',
        keywords: 'import hang loat nhom san pham'
      },
      {
        to: '/master-data?tab=areas',
        path: '/master-data',
        tabs: ['areas', 'geo'],
        defaultForPath: true,
        label: 'Địa bàn & Địa giới (Geo)',
        icon: 'globe',
        keywords: 'khu vuc tinh quan phuong dia ban mst_area'
      },
      {
        to: '/master-data?tab=cgroups',
        path: '/master-data',
        tabs: ['cgroups', 'csources', 'dfields', 'gov'],
        label: 'Phân loại & Trường động KH',
        icon: 'settings',
        keywords: 'nhom kh nguon kh truong dong giay to gov'
      },
      {
        to: '/media',
        path: '/media',
        label: 'Kho Media & CKFinder',
        icon: 'image',
        end: true,
        keywords: 'ckfinder connector standalone popup popups upload anh file'
      }
    ]
  },
  {
    key: 'sales',
    label: 'Giá & Kênh bán',
    icon: 'order',
    defaultTo: '/orders',
    items: [
      {
        to: '/orders',
        path: '/orders',
        label: 'Đơn đặt hàng (OrderPO)',
        icon: 'order',
        end: true,
        keywords: 'don hang po duyet gia chiet khau cong no'
      },
      {
        to: '/customers',
        path: '/customers',
        label: 'Khách hàng & Đối tác',
        icon: 'users',
        end: true,
        keywords: 'khach hang dai ly ncc mst_customer'
      },
      {
        to: '/groups?tab=catalog_org',
        path: '/groups',
        tabs: ['catalog_org'],
        label: 'Public Catalog & Tenant',
        icon: 'globe',
        keywords: 'public catalog api multi tenant org x-api-key'
      }
    ]
  },
  {
    key: 'admin',
    label: 'Quản trị',
    icon: 'shield',
    defaultTo: '/portal?tab=biz',
    items: [
      {
        to: '/portal?tab=biz',
        path: '/portal',
        tabs: ['biz'],
        defaultForPath: true,
        label: 'Biz Web API Explorer',
        icon: 'code',
        keywords: 'biz web api explorer swagger'
      },
      {
        to: '/portal?tab=contact',
        path: '/portal',
        tabs: ['contact'],
        label: 'Liên hệ & Hỗ trợ',
        icon: 'phone',
        keywords: 'contact lien he ho tro'
      }
    ]
  }
]

function isItemActive(item, pathname, tabParam) {
  if (item.end) {
    return pathname === item.path && (!item.tabs || item.tabs.includes(tabParam))
  }
  if (pathname !== item.path) return false
  if (!item.tabs) return true
  if (tabParam) return item.tabs.includes(tabParam)
  return Boolean(item.defaultForPath)
}

function findRouteMatch(pathname, search) {
  const tabParam = new URLSearchParams(search).get('tab') || ''
  for (const mod of MODULES) {
    const hit = mod.items.find(it => isItemActive(it, pathname, tabParam))
    if (hit) return { mod, item: hit }
  }
  return { mod: MODULES[0], item: MODULES[0].items[0] }
}

/**
 * Bố cục 2 tầng eCore+ (Top Navbar thương hiệu + Sub-Sidebar trắng thu gọn + Breadcrumb Subbar).
 * @param {{ orgTick: number }} props
 */
function Layout({ orgTick }) {
  const loc = useLocation()
  const navigate = useNavigate()
  const [sidebarCollapsed, setSidebarCollapsed] = useState(false)
  const [navQuery, setNavQuery] = useState('')
  const [cmdOpen, setCmdOpen] = useState(false)

  const tabParam = useMemo(() => new URLSearchParams(loc.search).get('tab') || '', [loc.search])
  const routeMatch = useMemo(() => findRouteMatch(loc.pathname, loc.search), [loc.pathname, loc.search])
  const [activeModuleKey, setActiveModuleKey] = useState(() => routeMatch.mod.key)

  useEffect(() => {
    setActiveModuleKey(routeMatch.mod.key)
  }, [routeMatch.mod.key])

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

  const activeModule = useMemo(
    () => MODULES.find(m => m.key === activeModuleKey) || MODULES[0],
    [activeModuleKey]
  )

  const filteredSubItems = useMemo(() => {
    const q = navQuery.trim().toLowerCase()
    if (!q) return activeModule.items
    return activeModule.items.filter(
      it => it.label.toLowerCase().includes(q) || it.keywords.includes(q)
    )
  }, [activeModule, navQuery])

  const flatCommands = useMemo(() => {
    const list = []
    MODULES.forEach(m => {
      m.items.forEach(it => {
        list.push({ label: it.label, group: m.label, path: it.to })
      })
    })
    return list
  }, [])

  const handleSelectModule = (mod) => {
    setActiveModuleKey(mod.key)
    setNavQuery('')
    navigate(mod.defaultTo)
  }

  const orgName = getOrgName()

  return (
    <div className="ecore-shell">
      <header className="ecore-topbar">
        <Link to="/" className="ecore-brand" onClick={() => setActiveModuleKey('overview')}>
          <div className="ecore-brand-mark">P</div>
          <div>
            <div className="ecore-brand-name">MiniPIM</div>
            <div className="ecore-brand-sub">ProductCenter PIM Pro</div>
          </div>
        </Link>

        <nav className="ecore-top-tabs" aria-label="Phân hệ chính">
          {MODULES.map(mod => {
            const active = mod.key === activeModule.key
            return (
              <button
                key={mod.key}
                type="button"
                className={`ecore-top-tab${active ? ' active' : ''}`}
                onClick={() => handleSelectModule(mod)}
              >
                <Icon name={mod.icon} size={15} />
                <span>{mod.label}</span>
              </button>
            )
          })}
        </nav>

        <div className="ecore-top-right">
          <button type="button" className="ecore-top-btn" onClick={() => setCmdOpen(true)}>
            <Icon name="search" size={14} />
            <span>Tìm nhanh</span>
            <span className="ecore-kbd">Ctrl+K</span>
          </button>
          <a
            href="https://minisso.onrender.com/portal"
            className="ecore-top-btn"
            target="_blank"
            rel="noreferrer"
          >
            <Icon name="external" size={14} />
            <span>Portal</span>
          </a>
        </div>
      </header>

      <div className="ecore-body">
        <aside className={`ecore-sidebar${sidebarCollapsed ? ' collapsed' : ''}`}>
          <div className="ecore-sidebar-head">
            <span className="ecore-sidebar-title">{activeModule.label}</span>
            <button
              type="button"
              className="ecore-collapse-btn"
              title={sidebarCollapsed ? 'Mở rộng menu trái' : 'Thu gọn menu trái'}
              aria-label={sidebarCollapsed ? 'Mở rộng menu trái' : 'Thu gọn menu trái'}
              onClick={() => setSidebarCollapsed(c => !c)}
            >
              <Icon name={sidebarCollapsed ? 'chevronRight' : 'chevronLeft'} size={15} />
            </button>
          </div>

          <div className="ecore-sidebar-search">
            <input
              placeholder="Lọc nhanh phân hệ…"
              value={navQuery}
              onChange={e => setNavQuery(e.target.value)}
            />
          </div>

          <nav className="ecore-subnav" aria-label="Chức năng phân hệ">
            {filteredSubItems.map(it => {
              const active = isItemActive(it, loc.pathname, tabParam)
              return (
                <Link
                  key={it.to}
                  to={it.to}
                  title={sidebarCollapsed ? it.label : undefined}
                  className={`ecore-sublink${active ? ' active' : ''}`}
                >
                  <Icon name={it.icon} size={16} />
                  <span>{it.label}</span>
                </Link>
              )
            })}
            {filteredSubItems.length === 0 && (
              <div className="muted" style={{ padding: '10px 8px', fontSize: 12 }}>
                Không có mục khớp từ khóa.
              </div>
            )}
          </nav>

          <div className="ecore-sidebar-foot" key={orgTick}>
            <div style={{ minWidth: 0 }}>
              <div style={{ fontWeight: 600, color: 'var(--text)', whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }}>
                {orgName}
              </div>
              <div style={{ fontSize: 11 }}>100% 1:1 ProductCenter</div>
            </div>
            <span className="badge primary" style={{ fontSize: 10 }}>PIM</span>
          </div>
        </aside>

        <div className="ecore-main">
          <div className="ecore-subbar">
            <div className="breadcrumb">
              <span>MiniPIM</span>
              <span>›</span>
              <span>{routeMatch.mod.label}</span>
              <span>›</span>
              <strong>{routeMatch.item.label}</strong>
            </div>
            <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
              <span className="pill">Tổ chức: {orgName}</span>
              <a
                href="/Mst_Product/BindDataMst_Product"
                className="btn ghost xs"
                target="_blank"
                rel="noreferrer"
              >
                MVC Legacy
              </a>
            </div>
          </div>

          <main className="content-body">
            <Outlet />
          </main>
        </div>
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
 * Thành phần gốc định tuyến toàn bộ ứng dụng MiniPIM.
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
