/**
 * App.jsx — Khung ứng dụng MiniPIM theo chuẩn VinaCore UI/UX Pro Max (1-Sidebar + Topbar Hub).
 * - Topbar trắng sạch (#ffffff, sticky) gồm nút thu gọn Sidebar + App Switcher + Brand + Breadcrumb + NotifBell + LanguageSwitcher + Tài khoản.
 * - Single Left Sidebar trắng sạch, mặc định thu gọn các nhóm quy trình 4 bước & danh mục dùng chung.
 * - Giữ nguyên 100% route, API, CRUD và màn hình 2019.4.ProductCenter.
 */
import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, Outlet, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { api, getOrgName } from './api'
import { CommandPalette, Icon } from './components/EnterprisePrimitives'
import { Modal } from './components/UiKit'
import { envSsoAuthority } from './vinacore-ui/config/ssoAuthority.js'
import {
  VinaAppSwitcherButton,
  VinaNotifBell,
  VinaRowDetailHost,
  VinaLanguageSwitcher,
  VinaCopilotDrawer,
  VinaPageExportProvider,
  useVinaPageExportContext
} from './vinacore-ui/index.js'
import DashboardPage from './pages/DashboardPage'
import ProductsPage from './pages/ProductsPage'
import ProductDetailPage from './pages/ProductDetailPage'
import ProductHierarchyPage from './pages/ProductHierarchyPage'
import GroupsImportPage from './pages/GroupsImportPage'
import CustomersPage from './pages/CustomersPage'
import OrderPosPage from './pages/OrderPosPage'
import OrderPoDetailPage from './pages/OrderPoDetailPage'
import MasterDataPage from './pages/MasterDataPage'
import MediaManagerPage from './pages/MediaManagerPage'
import SpecPricesPage from './pages/SpecPricesPage'
import SystemPortalPage from './pages/SystemPortalPage'
import ScreensCatalogPage from './pages/ScreensCatalogPage'
import BiReportsPage from './pages/BiReportsPage'
import ApprovalCenterPage from './pages/ApprovalCenterPage'

const MASTER_SIDEBAR_ITEMS = [
  { to: '/customers', path: '/customers', label: 'Khách hàng', icon: 'users', end: true, keywords: 'khach hang mst_customer' },
  { to: '/products', path: '/products', label: 'Sản phẩm & Định mức', icon: 'package', end: true, keywords: 'san pham bom mst_product' },
  { to: '/master-data?tab=areas', path: '/master-data', tabs: ['areas'], label: 'Khu vực', icon: 'globe', keywords: 'khu vuc mst_area' },
  { to: '/master-data?tab=cgroups', path: '/master-data', tabs: ['cgroups'], label: 'Nhóm KH', icon: 'layers', keywords: 'nhom kh mst_customergroup' },
  { to: '/master-data?tab=csources', path: '/master-data', tabs: ['csources'], label: 'Nguồn KH', icon: 'folder', keywords: 'nguon kh mst_customersource' },
  { to: '/master-data?tab=provinces', path: '/master-data', tabs: ['provinces'], label: 'Tỉnh/Thành', icon: 'globe', keywords: 'tinh thanh mst_province' },
  { to: '/master-data?tab=districts', path: '/master-data', tabs: ['districts'], label: 'Quận/Huyện', icon: 'globe', keywords: 'quan huyen mst_district' },
  { to: '/master-data?tab=wards', path: '/master-data', tabs: ['wards'], label: 'Phường/Xã', icon: 'globe', keywords: 'phuong xa mst_ward' },
  { to: '/master-data?tab=gov', path: '/master-data', tabs: ['gov'], label: 'Loại giấy tờ', icon: 'file', keywords: 'loai giay to mst_govidtype' }
]

const MODULES = [
  {
    key: 'tier1',
    label: 'Sản phẩm & Định mức',
    tierTitle: 'Bước 1 · Dữ liệu nền & Sản phẩm',
    icon: 'package',
    defaultTo: '/products',
    items: [
      {
        to: '/groups?tab=groups',
        path: '/groups',
        tabs: ['groups'],
        defaultForPath: true,
        label: 'Nhóm sản phẩm, Thương hiệu & Thuế',
        icon: 'folder',
        keywords: 'nhom hang phan loai brand vat dvt'
      },
      {
        to: '/products',
        path: '/products',
        label: 'Sản phẩm & Định mức',
        icon: 'package',
        end: true,
        keywords: 'san pham hang hoa sku gia bom mst_product'
      },
      {
        to: '/hierarchy?tab=tree',
        path: '/hierarchy',
        tabs: ['tree'],
        defaultForPath: true,
        label: 'Cây phân cấp & Đơn vị tính',
        icon: 'layers',
        keywords: 'bom dinh muc l2prd cay phan cap don vi tinh'
      },
      {
        to: '/hierarchy?tab=bom',
        path: '/hierarchy',
        tabs: ['bom'],
        label: 'Định mức & Thành phần',
        icon: 'wrench',
        keywords: 'bom dinh muc thanh phan'
      },
      {
        to: '/hierarchy?tab=other',
        path: '/hierarchy',
        tabs: ['other'],
        label: 'Thông số Kỹ thuật SP',
        icon: 'file',
        keywords: 'ky thuat thong tin khac'
      },
      {
        to: '/customers',
        path: '/customers',
        label: 'Khách hàng',
        icon: 'users',
        end: true,
        keywords: 'khach hang dai ly ncc mst_customer'
      },
      {
        to: '/master-data?tab=areas',
        path: '/master-data',
        tabs: ['areas', 'provinces', 'districts', 'wards', 'geo'],
        defaultForPath: true,
        label: 'Khu vực & Địa giới',
        icon: 'globe',
        keywords: 'khu vuc tinh quan phuong dia ban mst_area'
      },
      {
        to: '/master-data?tab=cgroups',
        path: '/master-data',
        tabs: ['cgroups', 'csources', 'dfields', 'gov'],
        label: 'Phân loại & Trường tùy chỉnh KH',
        icon: 'settings',
        keywords: 'nhom kh nguon kh truong dong giay to'
      }
    ]
  },
  {
    key: 'tier2',
    label: 'Hình ảnh & Kiểm duyệt',
    tierTitle: 'Bước 2 · Hình ảnh & Kiểm duyệt',
    icon: 'image',
    defaultTo: '/media',
    items: [
      {
        to: '/media',
        path: '/media',
        label: 'Kho ảnh & Tài nguyên',
        icon: 'image',
        end: true,
        keywords: 'media upload anh tai lieu dam'
      },
      {
        to: '/groups?tab=import_groups',
        path: '/groups',
        tabs: ['import_groups', 'import_products', 'bulk_diff'],
        label: 'Nhập & Đối chiếu hàng loạt',
        icon: 'warehouse',
        keywords: 'import hang loat nhom san pham preview diff'
      },
      {
        to: '/approvals',
        path: '/approvals',
        label: 'Kiểm duyệt & Phê duyệt thay đổi',
        icon: 'shield',
        end: true,
        keywords: 'phe duyet maker checker approval version rollback eco'
      }
    ]
  },
  {
    key: 'tier3',
    label: 'Giá & Bán đa kênh',
    tierTitle: 'Bước 3 · Bảng giá & Đồng bộ kênh bán',
    icon: 'order',
    defaultTo: '/spec-prices',
    items: [
      {
        to: '/spec-prices',
        path: '/spec-prices',
        label: 'Phiên bản & Bảng giá',
        icon: 'finance',
        end: true,
        keywords: 'bang gia quy cach chiet khau dai ly specprice'
      },
      {
        to: '/orders',
        path: '/orders',
        label: 'Đơn đặt hàng Đại lý (PO)',
        icon: 'order',
        end: true,
        keywords: 'don hang po duyet gia chiet khau cong no'
      },
      {
        to: '/reports?tab=syndication',
        path: '/reports',
        tabs: ['syndication'],
        label: 'Đồng bộ kênh bán & Lỗi gửi',
        icon: 'globe',
        keywords: 'kenh ban shopee tiktok outbox syndication dlq'
      },
      {
        to: '/groups?tab=catalog_org',
        path: '/groups',
        tabs: ['catalog_org'],
        label: 'Danh mục Công khai & Tổ chức',
        icon: 'globe',
        keywords: 'public catalog multi tenant org'
      }
    ]
  },
  {
    key: 'tier4',
    label: 'Điều hành & Báo cáo',
    tierTitle: 'Bước 4 · Điều hành & Báo cáo',
    icon: 'dashboard',
    defaultTo: '/',
    items: [
      {
        to: '/',
        path: '/',
        label: 'Bảng điều hành',
        icon: 'dashboard',
        end: true,
        keywords: 'dashboard kpi tong quan bieu do pipeline'
      },
      {
        to: '/reports',
        path: '/reports',
        tabs: ['completeness', 'bom_margin', 'price_gov', 'dam_compliance'],
        defaultForPath: true,
        label: 'Báo cáo Độ đầy đủ & Biên lợi nhuận',
        icon: 'chart',
        keywords: 'bao cao bi completeness bom margin scorecard'
      },
      {
        to: '/portal?tab=about',
        path: '/portal',
        tabs: ['about', 'biz', 'contact'],
        defaultForPath: true,
        label: 'Cổng Kết nối & Hỗ trợ',
        icon: 'code',
        keywords: 'about ket noi tich hop lien he ho tro'
      },
      {
        to: '/screens-catalog',
        path: '/screens-catalog',
        label: 'Tất cả màn hình',
        icon: 'layers',
        end: true,
        keywords: 'tat ca man hinh react spa schema'
      }
    ]
  }
]

// Chỉ các màn hình dạng bảng/báo cáo/chứng từ mới được hiển thị thanh xuất Excel/PDF.
const EXPORT_ROUTES = ['/products', '/customers', '/orders', '/spec-prices', '/master-data', '/reports', '/approvals', '/groups', '/hierarchy', '/media']


const ROW_HINT = 'Nhấp đúp để xem chi tiết'

/** Dòng dữ liệu của bảng (bỏ dòng trống/đang tải chỉ có 1 ô gộp cột). */
function dataRowOf(target) {
  const tr = target.closest?.('tbody tr')
  if (!tr || tr.cells.length < 2) return null
  return tr
}

/** Lấy cặp tiêu đề cột → giá trị của một dòng để hiện trong hộp chi tiết chung. */
function rowToPairs(tr) {
  const heads = Array.from(tr.closest('table')?.querySelectorAll('thead th') || []).map(th => th.innerText.trim())
  return Array.from(tr.cells)
    .map((td, i) => ({ k: heads[i] || '', v: td.innerText.trim() }))
    .filter(p => p.k && p.v && p.k !== 'Thao tác')
}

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
  if (pathname.startsWith('/products/')) {
    return {
      mod: MODULES[0],
      item: { label: pathname === '/products/new' ? 'Tạo mới hàng hóa (SKU)' : 'Hồ sơ chi tiết Sản phẩm (SKU)' }
    }
  }
  if (pathname.startsWith('/order-pos/')) {
    return {
      mod: MODULES[2],
      item: { label: pathname === '/order-pos/new' ? 'Lập Đơn đặt hàng Đại lý (PO)' : 'Chi tiết Đơn đặt hàng (PO)' }
    }
  }
  const tabParam = new URLSearchParams(search).get('tab') || ''
  for (const mod of MODULES) {
    const hit = mod.items.find(it => isItemActive(it, pathname, tabParam))
    if (hit) return { mod, item: hit }
  }
  return { mod: MODULES[0], item: MODULES[0].items[0] }
}

/**
 * Bố cục 2 tầng Enterprise (Top Navbar thương hiệu + Sub-Sidebar trắng thu gọn + Breadcrumb Subbar).
 * @param {{ orgTick: number }} props
 */
function Layout({ orgTick }) {
  const loc = useLocation()
  const navigate = useNavigate()
  const [sidebarCollapsed, setSidebarCollapsed] = useState(false)
  const [mobileNavOpen, setMobileNavOpen] = useState(false)
  const [navQuery, setNavQuery] = useState('')
  const [cmdOpen, setCmdOpen] = useState(false)
  const [pimRole, setPimRole] = useState('Product Manager')
  const [session, setSession] = useState({
    authenticated: false,
    checked: false,
    name: null,
    email: null,
    tenant: null,
    roles: [],
    ssoAuthority: envSsoAuthority(),
    ssoLoginUrl: '/api/auth/sso/login',
    ssoRegisterUrl: envSsoAuthority() ? `${envSsoAuthority()}/register` : '',
    ssoPortalUrl: envSsoAuthority() ? `${envSsoAuthority()}/portal` : ''
  })
  const [ssoError, setSsoError] = useState('')
  const [sessionModalOpen, setSessionModalOpen] = useState(false)
  const [rowDetail, setRowDetail] = useState(null)
  const [flashMsg, setFlashMsg] = useState(null)
  const [exportBusy, setExportBusy] = useState('')
  const { exportConfig } = useVinaPageExportContext()

  const flash = useCallback((ok, text) => {
    setFlashMsg({ ok, text })
    setTimeout(() => {
      setFlashMsg(cur => (cur?.text === text ? null : cur))
    }, 5500)
  }, [])

  const startSsoLogin = useCallback(() => {
    const returnTo = `${window.location.pathname}${window.location.search}${window.location.hash}`
    const base = session?.ssoLoginUrl || '/api/auth/sso/login'
    window.location.assign(`${base}?returnTo=${encodeURIComponent(returnTo)}`)
  }, [session?.ssoLoginUrl])

  const fetchSession = useCallback(async () => {
    try {
      const r = await fetch('/api/auth/session', { credentials: 'same-origin' })
      if (r.ok) {
        const data = await r.json()
        setSession(prev => ({ ...prev, ...data, checked: true }))
        return data
      }
    } catch {}
    setSession(prev => ({ ...prev, authenticated: false, checked: true }))
    return null
  }, [])

  const handleLogout = async () => {
    let ssoLogoutUrl = null
    try {
      const res = await fetch('/api/auth/logout', { method: 'POST', credentials: 'same-origin' })
      const data = await res.json().catch(() => ({}))
      ssoLogoutUrl = data?.ssoLogoutUrl || null
    } catch {}
    setSession(prev => ({ ...prev, authenticated: false, checked: true, name: null, email: null, tenant: null, roles: [] }))
    if (ssoLogoutUrl) {
      window.location.assign(ssoLogoutUrl)
    }
  }

  const syncWorkspaceRole = async (nextRole) => {
    setPimRole(nextRole)
    await fetch('/api/v1/auth/workspace-session', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      credentials: 'same-origin',
      body: JSON.stringify({ role: nextRole, fullName: `Quản trị ${nextRole}`, email: 'pm@minipim.vn' })
    }).catch(() => {})
  }

  useEffect(() => {
    syncWorkspaceRole(pimRole)
    fetchSession()
  }, [])

  useEffect(() => {
    const params = new URLSearchParams(window.location.search)
    const ssoErr = params.get('sso_error')
    if (ssoErr) {
      setSsoError(ssoErr)
      params.delete('sso_error')
      const clean = `${window.location.pathname}${params.toString() ? `?${params}` : ''}${window.location.hash}`
      window.history.replaceState({}, '', clean)
    }
  }, [])

  const ssoRetrying = Boolean(
    ssoError &&
      (() => {
        try {
          return sessionStorage.getItem('vc_sso_retried') !== '1'
        } catch {
          return false
        }
      })()
  )

  useEffect(() => {
    if (session.authenticated) {
      try { sessionStorage.removeItem('vc_sso_retried') } catch {}
      return
    }
    if (!session.checked) return
    if (!ssoError) {
      startSsoLogin()
      return
    }
    try {
      if (sessionStorage.getItem('vc_sso_retried') !== '1') {
        const t = setTimeout(() => {
          try { sessionStorage.setItem('vc_sso_retried', '1') } catch {}
          startSsoLogin()
        }, 1200)
        return () => clearTimeout(t)
      }
    } catch {}
  }, [session.checked, session.authenticated, ssoError, startSsoLogin])

  const tabParam = useMemo(() => new URLSearchParams(loc.search).get('tab') || '', [loc.search])
  const routeMatch = useMemo(() => findRouteMatch(loc.pathname, loc.search), [loc.pathname, loc.search])
  const [activeModuleKey, setActiveModuleKey] = useState(() => routeMatch.mod.key)

  const [openGroups, setOpenGroups] = useState({})
  const toggleGroup = useCallback((key) => {
    setOpenGroups(prev => ({ ...prev, [key]: !prev[key] }))
  }, [])

  useEffect(() => {
    setActiveModuleKey(routeMatch.mod.key)
    setMobileNavOpen(false)
  }, [routeMatch.mod.key, loc.pathname, loc.search])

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

  const filteredTiers = useMemo(() => {
    const q = navQuery.trim().toLowerCase()
    if (!q) return MODULES
    return MODULES.map(m => ({
      ...m,
      items: m.items.filter(
        it => it.label.toLowerCase().includes(q) || it.keywords.includes(q) || m.tierTitle.toLowerCase().includes(q)
      )
    })).filter(m => m.items.length > 0)
  }, [navQuery])

  const filteredMasterItems = useMemo(() => {
    const q = navQuery.trim().toLowerCase()
    if (!q) return MASTER_SIDEBAR_ITEMS
    return MASTER_SIDEBAR_ITEMS.filter(
      it => it.label.toLowerCase().includes(q) || it.keywords.includes(q)
    )
  }, [navQuery])

  const flatCommands = useMemo(() => {
    const list = []
    MODULES.forEach(m => {
      m.items.forEach(it => {
        list.push({ label: it.label, group: m.label, path: it.to })
      })
    })
    MASTER_SIDEBAR_ITEMS.forEach(it => {
      list.push({ label: it.label, group: 'Danh mục Master', path: it.to })
    })
    return list
  }, [])

  // Nhấp đúp 1 dòng bảng: mở form Sửa sẵn có của dòng; không có thì mở hộp xem chi tiết chung.
  const onTableDoubleClick = (e) => {
    if (e.target.closest('input,button,a,select,textarea,label,[data-no-row-detail="true"]')) return
    const tr = dataRowOf(e.target)
    if (!tr || !tr.isConnected || tr.closest('[data-no-row-detail="true"]')) return
    const editBtn = Array.from(tr.querySelectorAll('button')).find(b => /^(Sửa|Chi tiết|Xem)/.test(b.innerText.trim()))
    if (editBtn) return editBtn.click()
    if (tr.classList.contains('tr-click')) return // click đầu của nhấp đúp đã mở chi tiết
    const pairs = rowToPairs(tr)
    if (pairs.length) setRowDetail({ title: pairs[0].v, pairs })
  }
  const onTableHover = (e) => {
    const tr = dataRowOf(e.target)
    if (tr && !tr.title) tr.title = ROW_HINT
  }

  const handleScreenExport = async (kind) => {
    if (exportBusy) return
    const handler = kind === 'xlsx' ? exportConfig?.onExportExcel : exportConfig?.onExportPdf
    if (!handler) {
      flash(false, `Màn hình "${routeMatch.item?.label || 'hiện tại'}" chưa sẵn sàng dữ liệu để xuất ${kind.toUpperCase()}.`)
      return
    }
    setExportBusy(kind)
    try {
      await handler()
      flash(true, `Đã xuất ${kind === 'xlsx' ? 'Excel (.xlsx)' : 'PDF (.pdf)'} cho màn hình: ${exportConfig?.title || routeMatch.item?.label}.`)
    } catch (e) {
      flash(false, e?.message || 'Xuất tệp thất bại.')
    } finally {
      setExportBusy('')
    }
  }

  const orgName = getOrgName()
  const ssoAuthority = session?.ssoAuthority || envSsoAuthority()
  const ssoPortalUrl = session?.ssoPortalUrl || (ssoAuthority ? `${ssoAuthority}/portal` : '')
  const copilotRoleLabel = (session?.authenticated && session?.roles?.length) ? session.roles.join(', ') : pimRole

  const searching = navQuery.trim().length > 0
  const masterOpen = searching || !!openGroups.master
  const showExportBar =
    (EXPORT_ROUTES.includes(loc.pathname) || loc.pathname.startsWith('/products/') || loc.pathname.startsWith('/order-pos/')) &&
    !!(exportConfig?.onExportExcel || exportConfig?.onExportPdf)

  if (!session.checked || (!session.authenticated && (!ssoError || ssoRetrying))) {
    return (
      <div style={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', background: '#0f172a', color: '#e2e8f0', padding: 24, textAlign: 'center' }}>
        <div>Đang đồng bộ phiên đăng nhập tập trung MiniSSO...</div>
      </div>
    )
  }

  if (!session.authenticated) {
    return (
      <div style={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', background: '#0f172a', padding: 24 }}>
        <div className="card" style={{ maxWidth: 420, width: '100%', textAlign: 'center', marginBottom: 0 }}>
          <h2>MiniPIM</h2>
          <p className="muted">Đăng nhập tập trung MiniSSO chưa hoàn tất ({ssoError}). Vui lòng thử lại.</p>
          <div style={{ display: 'flex', flexDirection: 'column', gap: 10, marginTop: 14 }}>
            <button type="button" className="btn" onClick={startSsoLogin}>Đăng nhập qua MiniSSO</button>
          </div>
        </div>
      </div>
    )
  }

  return (
    <div className={`pim-shell${sidebarCollapsed ? ' sidebar-collapsed' : ''}`}>
      <VinaRowDetailHost />
      <header className="pim-topbar">
        <div className="pim-top-left">
          <button
            type="button"
            className="mobile-menu-btn"
            aria-label="Mở menu"
            aria-expanded={mobileNavOpen}
            onClick={() => setMobileNavOpen(o => !o)}
          >
            <Icon name="menu" size={18} />
          </button>
          <button
            type="button"
            className="pim-collapse-top"
            title={sidebarCollapsed ? 'Mở rộng menu trái' : 'Thu gọn menu trái'}
            aria-label={sidebarCollapsed ? 'Mở rộng menu trái' : 'Thu gọn menu trái'}
            onClick={() => setSidebarCollapsed(c => !c)}
          >
            <Icon name={sidebarCollapsed ? 'panelLeftOpen' : 'panelLeftClose'} size={18} />
          </button>
          <VinaAppSwitcherButton />
          <Link to="/" className="pim-brand" onClick={() => setActiveModuleKey('tier4')}>
            <div className="pim-brand-mark">P</div>
            <div style={{ minWidth: 0 }}>
              <div className="pim-brand-name">MiniPIM</div>
              <div className="pim-brand-sub">Quản trị Danh mục Sản phẩm</div>
            </div>
          </Link>

          <div className="pim-top-context">
            <span className="pim-top-context-group">{routeMatch.mod.label}</span>
            <span style={{ color: '#94a3b8' }}>/</span>
            <strong>{routeMatch.item.label}</strong>
          </div>
        </div>

        <div className="pim-top-right">
          <button type="button" className="pim-top-btn pim-top-search-btn" onClick={() => setCmdOpen(true)}>
            <Icon name="search" size={14} />
            <span className="pim-top-btn-text">Tìm nhanh</span>
            <span className="pim-kbd">Ctrl+K</span>
          </button>
          <VinaNotifBell />
          <VinaLanguageSwitcher />
          <button
            type="button"
            className="pim-top-btn pim-top-user-btn"
            title={`${session.tenant ? `[${session.tenant}] ` : ''}${session.name || session.email || 'Tài khoản'}`}
            onClick={() => setSessionModalOpen(true)}
          >
            {session.tenant ? `[${session.tenant}] ` : ''}{session.name || session.email || 'Tài khoản'}
          </button>
          <button type="button" className="pim-top-btn" onClick={handleLogout}>
            <Icon name="logout" size={15} />
            <span>Đăng xuất</span>
          </button>
        </div>
      </header>

      <div className="pim-body">
        {mobileNavOpen && <div className="mobile-nav-backdrop" onClick={() => setMobileNavOpen(false)} />}
        <aside className={`pim-sidebar${sidebarCollapsed ? ' collapsed' : ''}${mobileNavOpen ? ' mobile-open' : ''}`}>
          <div className="pim-sidebar-head">
            <span className="pim-sidebar-title">Quy trình 4 bước</span>
            <button
              type="button"
              className="pim-sidebar-close"
              aria-label="Đóng menu"
              onClick={() => setMobileNavOpen(false)}
            >
              <Icon name="x" size={16} />
            </button>
          </div>

          <div className="pim-sidebar-search">
            <input
              placeholder="Lọc chức năng…"
              value={navQuery}
              onChange={e => setNavQuery(e.target.value)}
            />
          </div>

          <nav className="pim-subnav" aria-label="Quy trình 4 bước MiniPIM">
            {filteredTiers.map((tier, tIdx) => {
              const isOpen = searching || !!openGroups[tier.key]
              return (
                <React.Fragment key={tier.key}>
                  <button
                    type="button"
                    className="pim-group-btn"
                    aria-expanded={isOpen}
                    style={tIdx === 0 ? { marginTop: 0, borderTop: 'none' } : undefined}
                    onClick={() => toggleGroup(tier.key)}
                  >
                    <span className="pim-group-label">{tier.tierTitle}</span>
                    <span className="pim-group-chev" aria-hidden="true">
                      <Icon name={isOpen ? 'chevronDown' : 'chevronRight'} size={15} />
                    </span>
                  </button>
                  {isOpen && tier.items.map(it => {
                    const active = isItemActive(it, loc.pathname, tabParam)
                    return (
                      <Link
                        key={it.to}
                        to={it.to}
                        className={`pim-sublink${active ? ' active' : ''}`}
                      >
                        <Icon name={it.icon} size={16} />
                        <span>{it.label}</span>
                      </Link>
                    )
                  })}
                </React.Fragment>
              )
            })}
            {filteredTiers.length === 0 && (
              <div className="muted" style={{ padding: '10px 8px', fontSize: 12 }}>
                Không có mục khớp từ khóa.
              </div>
            )}

            <button
              type="button"
              className="pim-group-btn"
              aria-expanded={masterOpen}
              onClick={() => toggleGroup('master')}
            >
              <span className="pim-group-label">Danh mục dùng chung</span>
              <span className="pim-group-chev" aria-hidden="true">
                <Icon name={masterOpen ? 'chevronDown' : 'chevronRight'} size={15} />
              </span>
            </button>
            {masterOpen && filteredMasterItems.map(it => {
              const active = isItemActive(it, loc.pathname, tabParam)
              return (
                <Link
                  key={`master-${it.to}`}
                  to={it.to}
                  className={`pim-sublink${active ? ' active' : ''}`}
                >
                  <Icon name={it.icon} size={15} />
                  <span>{it.label}</span>
                </Link>
              )
            })}
          </nav>

          <div className="pim-sidebar-foot" key={orgTick}>
            <div style={{ minWidth: 0 }}>
              <div style={{ fontWeight: 600, color: 'var(--text)', whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }}>
                {orgName}
              </div>
              {ssoPortalUrl && (
                <a href={ssoPortalUrl} target="_blank" rel="noreferrer" style={{ fontSize: 11, fontWeight: 600 }}>
                  ← Cổng 39 App
                </a>
              )}
            </div>
            <span className="badge primary" style={{ fontSize: 10 }}>PIM</span>
          </div>
        </aside>

        <div className="pim-main">
          <div className="pim-subbar">
            <div className="breadcrumb">
              <span>MiniPIM</span>
              <span>›</span>
              <span>{routeMatch.mod.label}</span>
              <span>›</span>
              <strong>{routeMatch.item.label}</strong>
            </div>
            <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
              <select
                aria-label="Vai trò phiên làm việc"
                value={pimRole}
                onChange={e => syncWorkspaceRole(e.target.value)}
                style={{ width: 'auto', padding: '4px 8px', fontSize: 12, fontWeight: 600 }}
              >
                <option value="Product Manager">Vai trò: Quản lý sản phẩm</option>
                <option value="Merchandising">Vai trò: Quản lý ngành hàng</option>
                <option value="Admin">Vai trò: Quản trị viên</option>
                <option value="Guest">Vai trò: Khách xem</option>
              </select>
              <span className="pill">Tổ chức: {orgName}</span>
            </div>
          </div>

          <main className="content-body" onDoubleClick={onTableDoubleClick} onMouseOver={onTableHover}>
            {showExportBar && (
              <div className="pim-page-export no-print" style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, marginBottom: 12, flexWrap: 'wrap' }}>
                {exportConfig?.onExportExcel && (
                  <button type="button" className="btn ghost sm" disabled={!!exportBusy} onClick={() => handleScreenExport('xlsx')}>
                    <Icon name="file" size={14} />
                    <span>{exportBusy === 'xlsx' ? 'Đang xuất...' : 'Xuất Excel (.xlsx)'}</span>
                  </button>
                )}
                {exportConfig?.onExportPdf && (
                  <button type="button" className="btn ghost sm" disabled={!!exportBusy} onClick={() => handleScreenExport('pdf')}>
                    <Icon name="printer" size={14} />
                    <span>{exportBusy === 'pdf' ? 'Đang tạo...' : 'In / Tải PDF'}</span>
                  </button>
                )}
              </div>
            )}
            {flashMsg && (
              <div className={`flash ${flashMsg.ok ? 'ok' : 'err'}`} style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
                <span style={{ flex: 1 }}>{flashMsg.text}</span>
                <button type="button" className="btn gray sm" onClick={() => setFlashMsg(null)}>Đóng</button>
              </div>
            )}
            <Outlet context={{ flash }} />
          </main>
        </div>
      </div>

      <CommandPalette
        open={cmdOpen}
        onClose={() => setCmdOpen(false)}
        items={flatCommands}
        onNavigate={(path) => navigate(path)}
      />

      {rowDetail && (
        <Modal title={`Chi tiết: ${rowDetail.title}`} small onClose={() => setRowDetail(null)}
          footer={<button type="button" className="btn sm" onClick={() => setRowDetail(null)}>Đóng</button>}>
          <div className="dl" style={{ marginBottom: 0 }}>
            {rowDetail.pairs.map((p, i) => (
              <div className="dl-item" key={i}><span className="k">{p.k}</span><span className="v" style={{ whiteSpace: 'pre-line' }}>{p.v}</span></div>
            ))}
          </div>
        </Modal>
      )}

      {sessionModalOpen && (
        <Modal
          title="Tài khoản & Tổ chức (MiniSSO Tập trung)"
          small
          onClose={() => setSessionModalOpen(false)}
          footer={
            <>
              <button
                type="button"
                className="btn danger sm"
                onClick={() => {
                  setSessionModalOpen(false)
                  handleLogout()
                }}
              >
                Đăng xuất SSO
              </button>
              <a
                href={`${ssoAuthority}/privacy-consent`}
                target="_blank"
                rel="noreferrer"
                className="btn ghost sm"
                style={{ textDecoration: 'none' }}
              >
                Quản trị tài khoản &amp; NĐ 13
              </a>
              <button type="button" className="btn sm" onClick={() => setSessionModalOpen(false)}>Đóng</button>
            </>
          }
        >
          <div className="dl" style={{ marginBottom: 0 }}>
            <div className="dl-item"><span className="k">Tổ chức</span><span className="v"><b>{session?.tenant || 'VinaCore'}</b></span></div>
            <div className="dl-item"><span className="k">Người dùng</span><span className="v">{session?.name || '—'}</span></div>
            <div className="dl-item"><span className="k">Email</span><span className="v">{session?.email || '—'}</span></div>
            <div className="dl-item"><span className="k">Vai trò</span><span className="v mono">{(session?.roles || []).join(', ') || 'User'}</span></div>
          </div>
        </Modal>
      )}

      <VinaCopilotDrawer
        key={session?.email || pimRole}
        botName="PimCopilot"
        ssoLoginUrl="/api/auth/sso/login"
        providerLabel="Gemini 3.5 Flash AI"
        roleLabel={copilotRoleLabel}
        welcomeMessage="Xin chào! Tôi là PimCopilot — trợ lý quản lý sản phẩm & ngành hàng của MiniPIM. Hãy hỏi về độ sẵn sàng kênh Shopee/TikTok/Website, tra cứu mã hàng & định mức, thống kê hình ảnh hoặc tạo sản phẩm nháp (có Thẻ Xác Nhận)."
        suggestedPrompts={[
          'Thống kê hình ảnh và độ đầy đủ danh mục hiện tại',
          'Kiểm tra độ sẵn sàng phân phối đa kênh Shopee và Website',
          'Tra cứu mã hàng và định mức cuộn giá vốn',
          'Tạo sản phẩm nháp mới Bộ lọc gió cabin mã PT-LOC-TEST giá bán 350000'
        ]}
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
    <VinaPageExportProvider>
      <Routes>
        <Route path="/" element={<Layout orgTick={orgTick} />}>
          <Route index element={<DashboardPage />} />
          <Route path="products" element={<ProductsPage />} />
          <Route path="products/new" element={<ProductDetailPage />} />
          <Route path="products/:id" element={<ProductDetailPage />} />
          <Route path="hierarchy" element={<ProductHierarchyPage />} />
          <Route path="groups" element={<GroupsImportPage onOrgChanged={() => setOrgTick(t => t + 1)} />} />
          <Route path="customers" element={<CustomersPage />} />
          <Route path="orders" element={<OrderPosPage />} />
          <Route path="order-pos/new" element={<OrderPoDetailPage />} />
          <Route path="order-pos/:id" element={<OrderPoDetailPage />} />
          <Route path="spec-prices" element={<SpecPricesPage />} />
          <Route path="master-data" element={<MasterDataPage />} />
          <Route path="media" element={<MediaManagerPage />} />
          <Route path="portal" element={<SystemPortalPage />} />
          <Route path="screens-catalog" element={<ScreensCatalogPage />} />
          <Route path="reports" element={<BiReportsPage />} />
          <Route path="approvals" element={<ApprovalCenterPage />} />
        </Route>
      </Routes>
    </VinaPageExportProvider>
  )
}
