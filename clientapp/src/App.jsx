/**
 * App.jsx — Khung ứng dụng MiniPIM theo chuẩn 2-level Enterprise Layout.
 * - Top Navbar 56px (#059669 Emerald Product Catalog) gồm Brand + 5 tab phân hệ cấp 1 + Ctrl+K + Portal.
 * - Left Sub-Sidebar trắng sạch, thu gọn được, chỉ hiển thị các màn hình con thuộc phân hệ đang chọn.
 * - Giữ nguyên 100% route, API, CRUD và màn hình 2019.4.ProductCenter.
 */
import React, { useEffect, useMemo, useState } from 'react'
import { Link, Outlet, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { api, getOrgName } from './api'
import { CommandPalette, Icon } from './components/EnterprisePrimitives'
import { Modal } from './components/UiKit'
import { VinaCopilotDrawer, VinaConsentCheckbox, submitVinaConsent } from './vinacore-ui/index.js'
import DashboardPage from './pages/DashboardPage'
import ProductsPage from './pages/ProductsPage'
import ProductHierarchyPage from './pages/ProductHierarchyPage'
import GroupsImportPage from './pages/GroupsImportPage'
import CustomersPage from './pages/CustomersPage'
import OrderPosPage from './pages/OrderPosPage'
import MasterDataPage from './pages/MasterDataPage'
import MediaManagerPage from './pages/MediaManagerPage'
import SpecPricesPage from './pages/SpecPricesPage'
import SystemPortalPage from './pages/SystemPortalPage'
import ScreensCatalogPage from './pages/ScreensCatalogPage'
import BiReportsPage from './pages/BiReportsPage'
import ApprovalCenterPage from './pages/ApprovalCenterPage'

const MASTER_SIDEBAR_ITEMS = [
  { to: '/customers', path: '/customers', label: 'Khách hàng Mst_Customer', icon: 'users', end: true, keywords: 'khach hang mst_customer' },
  { to: '/products', path: '/products', label: 'Sản phẩm & BOM Mst_Product', icon: 'package', end: true, keywords: 'san pham bom mst_product' },
  { to: '/master-data?tab=areas', path: '/master-data', tabs: ['areas'], label: 'Khu vực Mst_Area', icon: 'globe', keywords: 'khu vuc mst_area' },
  { to: '/master-data?tab=cgroups', path: '/master-data', tabs: ['cgroups'], label: 'Nhóm KH Mst_CustomerGroup', icon: 'layers', keywords: 'nhom kh mst_customergroup' },
  { to: '/master-data?tab=csources', path: '/master-data', tabs: ['csources'], label: 'Nguồn KH Mst_CustomerSource', icon: 'folder', keywords: 'nguon kh mst_customersource' },
  { to: '/master-data?tab=provinces', path: '/master-data', tabs: ['provinces'], label: 'Tỉnh/Thành Mst_Province', icon: 'globe', keywords: 'tinh thanh mst_province' },
  { to: '/master-data?tab=districts', path: '/master-data', tabs: ['districts'], label: 'Quận/Huyện Mst_District', icon: 'globe', keywords: 'quan huyen mst_district' },
  { to: '/master-data?tab=wards', path: '/master-data', tabs: ['wards'], label: 'Phường/Xã Mst_Ward', icon: 'globe', keywords: 'phuong xa mst_ward' },
  { to: '/master-data?tab=gov', path: '/master-data', tabs: ['gov'], label: 'Loại giấy tờ Mst_GovIDType', icon: 'file', keywords: 'loai giay to mst_govidtype' }
]

const MODULES = [
  {
    key: 'tier1',
    label: 'Đầu vào & SKU/BOM',
    tierTitle: 'Tầng 1 · Master Nền, SKU & BOM (B1–B2)',
    icon: 'package',
    defaultTo: '/products',
    items: [
      {
        to: '/groups?tab=groups',
        path: '/groups',
        tabs: ['groups'],
        defaultForPath: true,
        label: 'Nhóm SP, Brand & ĐVT/VAT',
        icon: 'folder',
        keywords: 'nhom hang phan loai brand vat dvt'
      },
      {
        to: '/products',
        path: '/products',
        label: 'Sản phẩm & BOM (Mst_Product)',
        icon: 'package',
        end: true,
        keywords: 'san pham hang hoa sku gia bom mst_product'
      },
      {
        to: '/hierarchy?tab=tree',
        path: '/hierarchy',
        tabs: ['tree'],
        defaultForPath: true,
        label: 'Cây phân cấp L2PRD & ĐVT',
        icon: 'layers',
        keywords: 'bom dinh muc l2prd cay phan cap don vi tinh'
      },
      {
        to: '/hierarchy?tab=bom',
        path: '/hierarchy',
        tabs: ['bom'],
        label: 'Định mức BOM & Thành phần',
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
        label: 'Khách hàng (Mst_Customer)',
        icon: 'users',
        end: true,
        keywords: 'khach hang dai ly ncc mst_customer'
      },
      {
        to: '/master-data?tab=areas',
        path: '/master-data',
        tabs: ['areas', 'provinces', 'districts', 'wards', 'geo'],
        defaultForPath: true,
        label: 'Khu vực & Địa giới (Geo)',
        icon: 'globe',
        keywords: 'khu vuc tinh quan phuong dia ban mst_area'
      },
      {
        to: '/master-data?tab=cgroups',
        path: '/master-data',
        tabs: ['cgroups', 'csources', 'dfields', 'gov'],
        label: 'Phân loại & Trường động KH',
        icon: 'settings',
        keywords: 'nhom kh nguon kh truong dong giay to'
      }
    ]
  },
  {
    key: 'tier2',
    label: 'DAM & Kiểm định ECO',
    tierTitle: 'Tầng 2 · Làm giàu DAM & Kiểm định ECO (B3–B4)',
    icon: 'image',
    defaultTo: '/media',
    items: [
      {
        to: '/media',
        path: '/media',
        label: 'Kho ảnh DAM & Tài nguyên',
        icon: 'image',
        end: true,
        keywords: 'media upload anh tai lieu dam'
      },
      {
        to: '/groups?tab=import_groups',
        path: '/groups',
        tabs: ['import_groups', 'import_products', 'bulk_diff'],
        label: 'Nhập & Đối chiếu Diff hàng loạt',
        icon: 'warehouse',
        keywords: 'import hang loat nhom san pham preview diff'
      },
      {
        to: '/approvals',
        path: '/approvals',
        label: 'Kiểm định >=90% & Phê duyệt ECO',
        icon: 'shield',
        end: true,
        keywords: 'phe duyet maker checker approval version rollback eco'
      }
    ]
  },
  {
    key: 'tier3',
    label: 'Giá & Đa kênh Outbox',
    tierTitle: 'Tầng 3 · Bảng giá & Đồng bộ Đa kênh (B5–B6)',
    icon: 'order',
    defaultTo: '/spec-prices',
    items: [
      {
        to: '/spec-prices',
        path: '/spec-prices',
        label: 'Phiên bản & Bảng giá SpecPrice',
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
        label: 'Đồng bộ Đa kênh Outbox & DLQ',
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
    label: 'Quản trị & Scorecard',
    tierTitle: 'Tầng 4 · Điều hành & Scorecard BI (B7)',
    icon: 'dashboard',
    defaultTo: '/',
    items: [
      {
        to: '/',
        path: '/',
        label: 'Bảng điều hành PIM (Pipeline)',
        icon: 'dashboard',
        end: true,
        keywords: 'dashboard kpi tong quan bieu do pipeline'
      },
      {
        to: '/reports',
        path: '/reports',
        tabs: ['completeness', 'bom_margin', 'price_gov', 'dam_compliance'],
        defaultForPath: true,
        label: 'Scorecard Độ phủ & Biên LN BOM',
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
        label: 'Tất cả Màn hình (React SPA)',
        icon: 'layers',
        end: true,
        keywords: 'tat ca man hinh react spa schema'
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
  const [consentOpen, setConsentOpen] = useState(false)
  const [consentEmail, setConsentEmail] = useState('pm@minipim.vn')
  const [consentName, setConsentName] = useState('Quản trị Danh mục PIM')
  const [consentVal, setConsentVal] = useState({ consentProfileAndLogin: false, consentPreferencesAndAiHistory: true })
  const [consentMsg, setConsentMsg] = useState('')

  const syncWorkspaceRole = async (nextRole) => {
    setPimRole(nextRole)
    await fetch('/api/v1/auth/workspace-session', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      credentials: 'same-origin',
      body: JSON.stringify({ role: nextRole, fullName: consentName, email: consentEmail })
    }).catch(() => {})
  }

  useEffect(() => { syncWorkspaceRole(pimRole) }, [])

  const tabParam = useMemo(() => new URLSearchParams(loc.search).get('tab') || '', [loc.search])
  const routeMatch = useMemo(() => findRouteMatch(loc.pathname, loc.search), [loc.pathname, loc.search])
  const [activeModuleKey, setActiveModuleKey] = useState(() => routeMatch.mod.key)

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

  const handleSelectModule = (mod) => {
    setActiveModuleKey(mod.key)
    setNavQuery('')
    navigate(mod.defaultTo)
  }

  const orgName = getOrgName()

  return (
    <div className="pim-shell">
      <header className="pim-topbar">
        <button
          type="button"
          className="mobile-menu-btn"
          aria-label="Mở menu"
          onClick={() => setMobileNavOpen(o => !o)}
        >
          <Icon name="menu" size={18} />
        </button>
        <Link to="/" className="pim-brand" onClick={() => setActiveModuleKey('tier4')}>
          <div className="pim-brand-mark">P</div>
          <div>
            <div className="pim-brand-name">MiniPIM</div>
            <div className="pim-brand-sub">Quản trị Danh mục Sản phẩm</div>
          </div>
        </Link>

        <nav className="pim-top-tabs" aria-label="Phân hệ chính">
          {MODULES.map(mod => {
            const active = mod.key === activeModule.key
            return (
              <button
                key={mod.key}
                type="button"
                className={`pim-top-tab${active ? ' active' : ''}`}
                onClick={() => handleSelectModule(mod)}
              >
                <Icon name={mod.icon} size={15} />
                <span>{mod.label}</span>
              </button>
            )
          })}
        </nav>

        <div className="pim-top-right">
          <Link to="/screens-catalog" className="pim-top-btn">
            <Icon name="layers" size={14} />
            <span>Danh mục Màn hình</span>
          </Link>
          <button type="button" className="pim-top-btn" onClick={() => setCmdOpen(true)}>
            <Icon name="search" size={14} />
            <span>Tìm nhanh</span>
            <span className="pim-kbd">Ctrl+K</span>
          </button>
          <a
            href="https://minisso.onrender.com/portal"
            className="pim-top-btn"
            target="_blank"
            rel="noreferrer"
          >
            <Icon name="external" size={14} />
            <span>Portal</span>
          </a>
        </div>
      </header>

      <div className="pim-body">
        {mobileNavOpen && <div className="mobile-nav-backdrop" onClick={() => setMobileNavOpen(false)} />}
        <aside className={`pim-sidebar${sidebarCollapsed ? ' collapsed' : ''}${mobileNavOpen ? ' mobile-open' : ''}`}>
          <div className="pim-sidebar-head">
            <span className="pim-sidebar-title">Quy trình 4 Tầng PIM</span>
            <button
              type="button"
              className="pim-collapse-btn"
              title={sidebarCollapsed ? 'Mở rộng menu trái' : 'Thu gọn menu trái'}
              aria-label={sidebarCollapsed ? 'Mở rộng menu trái' : 'Thu gọn menu trái'}
              onClick={() => setSidebarCollapsed(c => !c)}
            >
              <Icon name={sidebarCollapsed ? 'chevronRight' : 'chevronLeft'} size={15} />
            </button>
          </div>

          <div className="pim-sidebar-search">
            <input
              placeholder="Lọc chức năng & Master…"
              value={navQuery}
              onChange={e => setNavQuery(e.target.value)}
            />
          </div>

          <nav className="pim-subnav" aria-label="Quy trình 4 tầng MiniPIM">
            {filteredTiers.map((tier, tIdx) => (
              <React.Fragment key={tier.key}>
                <div className="pim-sidebar-section-head" style={tIdx === 0 ? { marginTop: 0, borderTop: 'none' } : undefined}>
                  {tier.tierTitle}
                </div>
                {tier.items.map(it => {
                  const active = isItemActive(it, loc.pathname, tabParam)
                  return (
                    <Link
                      key={it.to}
                      to={it.to}
                      title={sidebarCollapsed ? it.label : undefined}
                      className={`pim-sublink${active ? ' active' : ''}`}
                    >
                      <Icon name={it.icon} size={16} />
                      <span>{it.label}</span>
                    </Link>
                  )
                })}
              </React.Fragment>
            ))}
            {filteredTiers.length === 0 && (
              <div className="muted" style={{ padding: '10px 8px', fontSize: 12 }}>
                Không có mục khớp từ khóa.
              </div>
            )}

            <div className="pim-sidebar-section-head">Danh mục Master 1:1</div>
            {filteredMasterItems.map(it => {
              const active = isItemActive(it, loc.pathname, tabParam)
              return (
                <Link
                  key={`master-${it.to}`}
                  to={it.to}
                  title={sidebarCollapsed ? it.label : undefined}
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
              <div style={{ fontSize: 11 }}>Quản trị Master Data</div>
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
                <option value="Product Manager">Vai trò: Product Manager</option>
                <option value="Merchandising">Vai trò: Merchandising</option>
                <option value="Admin">Vai trò: Admin</option>
                <option value="Guest">Vai trò: Guest</option>
              </select>
              <button
                type="button"
                className="btn ghost sm"
                onClick={() => { setConsentMsg(''); setConsentOpen(true) }}
              >
                <Icon name="shield" size={14} /> NĐ 13/2023
              </button>
              <button
                type="button"
                className="btn ghost sm"
                onClick={() => api.exportPimExcel().catch(e => alert(e.message))}
              >
                <Icon name="file" size={14} /> Xuất Excel (.xlsx)
              </button>
              <button
                type="button"
                className="btn ghost sm"
                onClick={() => api.exportPimPdf().catch(e => alert(e.message))}
              >
                <Icon name="printer" size={14} /> In / Tải PDF
              </button>
              <span className="pill">Tổ chức: {orgName}</span>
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

      {consentOpen && (
        <Modal
          title="Quyền riêng tư & Đồng thuận Dữ liệu (NĐ 13/2023)"
          onClose={() => setConsentOpen(false)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setConsentOpen(false)}>Đóng</button>
              <button
                type="button"
                className="btn sm"
                disabled={!consentVal.consentProfileAndLogin || !consentEmail.trim() || !consentName.trim()}
                onClick={async () => {
                  try {
                    const saved = await submitVinaConsent('', {
                      userId: consentEmail.trim(),
                      email: consentEmail.trim(),
                      fullName: consentName.trim(),
                      role: pimRole,
                      systemCode: 'MiniPIM',
                      consentProfileAndLogin: consentVal.consentProfileAndLogin,
                      consentPreferencesAndAiHistory: consentVal.consentPreferencesAndAiHistory
                    })
                    setConsentMsg(`Đã lưu xác nhận đồng thuận NĐ 13/2023 (v${saved.policyVersion || '2026.1'}).`)
                  } catch (ex) {
                    setConsentMsg(ex?.message || 'Lỗi lưu đồng thuận.')
                  }
                }}
              >
                Lưu đồng thuận
              </button>
            </>
          }
        >
          <div style={{ display: 'grid', gap: 12 }}>
            <div className="form-grid-2">
              <div>
                <label className="fld-lbl">Họ và tên *</label>
                <input value={consentName} onChange={e => setConsentName(e.target.value)} required />
              </div>
              <div>
                <label className="fld-lbl">Email công việc *</label>
                <input type="email" value={consentEmail} onChange={e => setConsentEmail(e.target.value)} required />
              </div>
            </div>
            {consentMsg && <div className="flash ok" role="status"><span>{consentMsg}</span></div>}
            <VinaConsentCheckbox
              consentProfileAndLogin={consentVal.consentProfileAndLogin}
              consentPreferencesAndAiHistory={consentVal.consentPreferencesAndAiHistory}
              onChange={setConsentVal}
              showError={!consentVal.consentProfileAndLogin}
            />
          </div>
        </Modal>
      )}

      <VinaCopilotDrawer
        key={pimRole}
        botName="PimCopilot"
        providerLabel="Gemini 3.5 Flash AI"
        roleLabel={pimRole}
        welcomeMessage="Xin chào! Tôi là PimCopilot — trợ lý Product Manager & Merchandising của MiniPIM. Hãy hỏi về độ sẵn sàng kênh Shopee/TikTok/Website, tra cứu SKU & BOM roll-up, KPI DAM hoặc tạo SKU nháp (có Thẻ Xác Nhận)."
        suggestedPrompts={[
          'Thống kê DAM và KPI độ phủ Catalog hiện tại',
          'Kiểm tra độ sẵn sàng phân phối đa kênh Shopee và Website',
          'Tra cứu SKU và định mức BOM cuộn giá vốn',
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
    <Routes>
      <Route path="/" element={<Layout orgTick={orgTick} />}>
        <Route index element={<DashboardPage />} />
        <Route path="products" element={<ProductsPage />} />
        <Route path="hierarchy" element={<ProductHierarchyPage />} />
        <Route path="groups" element={<GroupsImportPage onOrgChanged={() => setOrgTick(t => t + 1)} />} />
        <Route path="customers" element={<CustomersPage />} />
        <Route path="orders" element={<OrderPosPage />} />
        <Route path="spec-prices" element={<SpecPricesPage />} />
        <Route path="master-data" element={<MasterDataPage />} />
        <Route path="media" element={<MediaManagerPage />} />
        <Route path="portal" element={<SystemPortalPage />} />
        <Route path="screens-catalog" element={<ScreensCatalogPage />} />
        <Route path="reports" element={<BiReportsPage />} />
        <Route path="approvals" element={<ApprovalCenterPage />} />
      </Route>
    </Routes>
  )
}
