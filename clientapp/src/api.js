const BASE_V1 = '/api/v1'
const BASE_API = '/api'

export function getApiKey() {
  try { return localStorage.getItem('minipim_api_key') || '' } catch { return '' }
}

export function setApiKey(key, orgName = '') {
  // Thẻ <img> không gửi được header X-Api-Key: máy chủ đọc tổ chức từ cookie này.
  document.cookie = `org_key=${encodeURIComponent(key || '')}; path=/; SameSite=Lax${key ? '' : '; max-age=0'}`
  try {
    if (key) {
      localStorage.setItem('minipim_api_key', key)
      if (orgName) localStorage.setItem('minipim_org_name', orgName)
    } else {
      localStorage.removeItem('minipim_api_key')
      localStorage.removeItem('minipim_org_name')
    }
  } catch { /* ignore */ }
}

export function getOrgName() {
  try { return localStorage.getItem('minipim_org_name') || 'Demo PIM (Mặc định)' } catch { return 'Demo PIM (Mặc định)' }
}

async function req(url, opts = {}) {
  const headers = { 'Content-Type': 'application/json', ...(opts.headers || {}) }
  const apiKey = getApiKey()
  if (apiKey) headers['X-Api-Key'] = apiKey

  const res = await fetch(url, {
    credentials: 'same-origin',
    ...opts,
    headers,
    body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined
  })
  const text = await res.text()
  let data = null
  try { data = text ? JSON.parse(text) : null } catch { data = text }
  if (!res.ok) {
    const msg = data?.error || data?.message || data?.title || `Lỗi HTTP ${res.status}`
    const err = new Error(msg)
    err.status = res.status
    err.errorCode = data?.errorCode
    throw err
  }
  return { data, cache: res.headers.get('X-Cache') }
}

export async function downloadFile(url, opts = {}, fallbackName = 'export.bin') {
  const headers = { ...(opts.headers || {}) }
  if (opts.body !== undefined) headers['Content-Type'] = 'application/json'
  const apiKey = getApiKey()
  if (apiKey) headers['X-Api-Key'] = apiKey

  const res = await fetch(url, {
    credentials: 'same-origin',
    method: opts.method || 'GET',
    headers,
    body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined
  })
  if (!res.ok) {
    let msg = `Lỗi xuất tệp HTTP ${res.status}`
    try {
      const data = await res.json()
      msg = data?.error || data?.message || msg
    } catch { /* ignore */ }
    throw new Error(msg)
  }
  const blob = await res.blob()
  const cd = res.headers.get('Content-Disposition') || ''
  const match = cd.match(/filename\*=UTF-8''([^;]+)|filename="?([^";]+)"?/i)
  const fileName = decodeURIComponent(match?.[1] || match?.[2] || fallbackName)
  const objUrl = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = objUrl
  a.download = fileName
  document.body.appendChild(a)
  a.click()
  a.remove()
  setTimeout(() => URL.revokeObjectURL(objUrl), 1500)
}

function qs(params = {}) {
  const sp = new URLSearchParams()
  Object.entries(params).forEach(([k, v]) => {
    if (v !== undefined && v !== null && String(v).trim() !== '') sp.set(k, String(v))
  })
  const s = sp.toString()
  return s ? `?${s}` : ''
}

export const api = {
  // Dashboard & Org & Public Catalog & Import
  dashboard: () => req(`${BASE_V1}/dashboard`),
  publicProducts: (q) => req(`${BASE_API}/products${qs({ q })}`),
  publicProduct: (code) => req(`${BASE_API}/products/${encodeURIComponent(code)}`),
  catalogPublic: (code) => req(`${BASE_V1}/catalog/${encodeURIComponent(code)}`),
  registerOrg: (name) => req(`${BASE_API}/orgs/register`, { method: 'POST', body: { name } }),
  importGroups: (rows) => req(`${BASE_API}/import/groups`, { method: 'POST', body: rows }),
  importProducts: (rows) => req(`${BASE_API}/import/products`, { method: 'POST', body: rows }),

  // Product Groups
  groups: () => req(`${BASE_V1}/groups`),
  createGroup: (b) => req(`${BASE_V1}/groups`, { method: 'POST', body: b }),
  updateGroup: (id, b) => req(`${BASE_V1}/groups/${id}`, { method: 'PUT', body: b }),
  deleteGroup: (id) => req(`${BASE_V1}/groups/${id}`, { method: 'DELETE' }),

  // Mst_Product
  products: (params = {}) => req(`${BASE_V1}/products${qs(params)}`),
  product: (id) => req(`${BASE_V1}/products/${id}`),
  saveProduct: (b) => req(`${BASE_V1}/products`, { method: 'POST', body: b }),
  updateProduct: (id, b) => req(`${BASE_V1}/products/${id}`, { method: 'PUT', body: b }),
  workflowProduct: (id, b) => req(`${BASE_V1}/products/${id}/workflow`, { method: 'POST', body: b }),
  variants: (id) => req(`${BASE_V1}/products/${id}/variants`),
  generateVariants: (id, b) => req(`${BASE_V1}/products/${id}/variants/generate`, { method: 'POST', body: b }),
  updateVariant: (variantId, b) => req(`${BASE_V1}/products/variants/${variantId}`, { method: 'PUT', body: b }),
  deleteVariant: (variantId) => req(`${BASE_V1}/products/variants/${variantId}`, { method: 'DELETE' }),
  stopProducts: (ids) => req(`${BASE_V1}/products/stop`, { method: 'POST', body: { ids } }),
  activeProducts: (ids) => req(`${BASE_V1}/products/active`, { method: 'POST', body: { ids } }),
  deleteProducts: (ids) => req(`${BASE_V1}/products/delete`, { method: 'POST', body: { ids } }),

  // LoadData hierarchy & Units
  loadProductHierarchy: (prcode) => req(`${BASE_V1}/products/load-data${qs({ prcode })}`),
  addProductUnit: (id, b) => req(`${BASE_V1}/products/${id}/units`, { method: 'POST', body: b }),
  deleteProductUnit: (id, unitId) => req(`${BASE_V1}/products/${id}/units/${unitId}`, { method: 'DELETE' }),

  // BOM & Search Ingredient & Other Info
  getBom: (id) => req(`${BASE_V1}/products/${id}/bom`),
  saveBom: (id, items) => req(`${BASE_V1}/products/${id}/bom`, { method: 'POST', body: { items } }),
  bomRollup: (id) => req(`${BASE_V1}/products/${id}/bom-rollup`),
  searchIngredients: (params = {}) => req(`${BASE_V1}/products/search-ingredient${qs(params)}`),
  bomLookup: (prdid) => req(`${BASE_V1}/products/bom-lookup${qs({ prdid })}`),
  getOtherInfo: (id) => req(`${BASE_V1}/products/${id}/other-info`),
  updateOtherInfo: (id, b) => req(`${BASE_V1}/products/${id}/other-info`, { method: 'PUT', body: b }),

  // Syndication Readiness, Outbox & BI Report + Bulk Preview/Diff + Versions + Approvals
  syndicationChannels: () => req(`${BASE_V1}/syndication/channels`),
  updateSyndicationChannel: (code, b) => req(`${BASE_V1}/syndication/channels/${encodeURIComponent(code)}`, { method: 'PUT', body: b }),
  syndicationReadiness: (params = {}) => req(`${BASE_V1}/syndication/readiness${qs(params)}`),
  syndicationSync: (b) => req(`${BASE_V1}/syndication/sync`, { method: 'POST', body: b }),
  syndicationOutbox: (params = {}) => req(`${BASE_V1}/syndication/outbox${qs(params)}`),
  retryOutboxJob: (id) => req(`${BASE_V1}/syndication/outbox/${id}/retry`, { method: 'POST' }),
  pimBiReport: () => req(`${BASE_V1}/reports/pim-bi`),
  bulkImportPreview: (rows) => req(`${BASE_V1}/import/bulk-preview`, { method: 'POST', body: { rows } }),
  bulkImportCommit: (rows) => req(`${BASE_V1}/import/bulk-commit`, { method: 'POST', body: { rows } }),
  productVersions: (id) => req(`${BASE_V1}/products/${id}/versions`),
  createProductSnapshot: (id, b) => req(`${BASE_V1}/products/${id}/snapshot`, { method: 'POST', body: b || {} }),
  rollbackProductVersion: (id, versionNo) => req(`${BASE_V1}/products/${id}/rollback/${versionNo}`, { method: 'POST' }),
  approvalsCenter: () => req(`${BASE_V1}/approvals`),

  // Mst_Customer
  customers: (params = {}) => req(`${BASE_V1}/customers${qs(params)}`),
  customer: (id) => req(`${BASE_V1}/customers/${id}`),
  checkCustomer: (b) => req(`${BASE_V1}/customers/check`, { method: 'POST', body: b }),
  saveCustomer: (b) => req(`${BASE_V1}/customers`, { method: 'POST', body: b }),
  updateCustomer: (id, b) => req(`${BASE_V1}/customers/${id}`, { method: 'PUT', body: b }),
  deleteCustomer: (id) => req(`${BASE_V1}/customers/${id}`, { method: 'DELETE' }),
  deleteCustomers: (ids) => req(`${BASE_V1}/customers/delete`, { method: 'POST', body: { ids } }),

  // Ord_Ord_OrderPO
  orderPos: (params = {}) => req(`${BASE_V1}/order-pos${qs(params)}`),
  orderPo: (id) => req(`${BASE_V1}/order-pos/${id}`),
  saveOrderPo: (b) => req(`${BASE_V1}/order-pos`, { method: 'POST', body: b }),
  updateOrderPo: (id, b) => req(`${BASE_V1}/order-pos/${id}`, { method: 'PUT', body: b }),
  approveOrderPo: (id) => req(`${BASE_V1}/order-pos/${id}/approve`, { method: 'POST' }),
  changeOrderPoStatus: (id, ordStatus) => req(`${BASE_V1}/order-pos/${id}/status`, { method: 'POST', body: { ordStatus } }),
  deleteOrderPo: (id) => req(`${BASE_V1}/order-pos/${id}`, { method: 'DELETE' }),

  // Mst_Area
  areas: (params = {}) => req(`${BASE_V1}/areas${qs(params)}`),
  createArea: (b) => req(`${BASE_V1}/areas`, { method: 'POST', body: b }),
  updateArea: (code, b) => req(`${BASE_V1}/areas/${encodeURIComponent(code)}`, { method: 'PUT', body: b }),
  deleteArea: (code) => req(`${BASE_V1}/areas/${encodeURIComponent(code)}`, { method: 'DELETE' }),

  // CustomerGroup & CustomerSource & DynamicFields
  customerGroups: (params = {}) => req(`${BASE_V1}/customer-groups${qs(params)}`),
  createCustomerGroup: (b) => req(`${BASE_V1}/customer-groups`, { method: 'POST', body: b }),
  updateCustomerGroup: (code, b) => req(`${BASE_V1}/customer-groups/${encodeURIComponent(code)}`, { method: 'PUT', body: b }),
  deleteCustomerGroup: (code) => req(`${BASE_V1}/customer-groups/${encodeURIComponent(code)}`, { method: 'DELETE' }),

  customerSources: (params = {}) => req(`${BASE_V1}/customer-sources${qs(params)}`),
  createCustomerSource: (b) => req(`${BASE_V1}/customer-sources`, { method: 'POST', body: b }),
  updateCustomerSource: (code, b) => req(`${BASE_V1}/customer-sources/${encodeURIComponent(code)}`, { method: 'PUT', body: b }),
  deleteCustomerSource: (code) => req(`${BASE_V1}/customer-sources/${encodeURIComponent(code)}`, { method: 'DELETE' }),

  dynamicFields: (params = {}) => req(`${BASE_V1}/customer-dynamic-fields${qs(params)}`),
  createDynamicField: (b) => req(`${BASE_V1}/customer-dynamic-fields`, { method: 'POST', body: b }),
  updateDynamicField: (code, b) => req(`${BASE_V1}/customer-dynamic-fields/${encodeURIComponent(code)}`, { method: 'PUT', body: b }),
  deleteDynamicField: (code) => req(`${BASE_V1}/customer-dynamic-fields/${encodeURIComponent(code)}`, { method: 'DELETE' }),

  // Province / District / Ward / GovIDType
  provinces: (params = {}) => req(`${BASE_V1}/provinces${qs(params)}`),
  createProvince: (b) => req(`${BASE_V1}/provinces`, { method: 'POST', body: b }),
  updateProvince: (code, b) => req(`${BASE_V1}/provinces/${encodeURIComponent(code)}`, { method: 'PUT', body: b }),
  deleteProvince: (code) => req(`${BASE_V1}/provinces/${encodeURIComponent(code)}`, { method: 'DELETE' }),

  districts: (params = {}) => req(`${BASE_V1}/districts${qs(params)}`),
  createDistrict: (b) => req(`${BASE_V1}/districts`, { method: 'POST', body: b }),
  updateDistrict: (code, b) => req(`${BASE_V1}/districts/${encodeURIComponent(code)}`, { method: 'PUT', body: b }),
  deleteDistrict: (code) => req(`${BASE_V1}/districts/${encodeURIComponent(code)}`, { method: 'DELETE' }),

  wards: (params = {}) => req(`${BASE_V1}/wards${qs(params)}`),
  createWard: (b) => req(`${BASE_V1}/wards`, { method: 'POST', body: b }),
  updateWard: (code, b) => req(`${BASE_V1}/wards/${encodeURIComponent(code)}`, { method: 'PUT', body: b }),
  deleteWard: (code) => req(`${BASE_V1}/wards/${encodeURIComponent(code)}`, { method: 'DELETE' }),

  govIdTypes: (params = {}) => req(`${BASE_V1}/gov-id-types${qs(params)}`),
  createGovIdType: (b) => req(`${BASE_V1}/gov-id-types`, { method: 'POST', body: b }),
  updateGovIdType: (code, b) => req(`${BASE_V1}/gov-id-types/${encodeURIComponent(code)}`, { method: 'PUT', body: b }),
  deleteGovIdType: (code) => req(`${BASE_V1}/gov-id-types/${encodeURIComponent(code)}`, { method: 'DELETE' }),

  // Wave 5: CKFinder Media Connector & DAM Repository
  mediaConnector: (params = {}) => req(`${BASE_V1}/media/connector${qs(params)}`),
  mediaList: (params = {}) => req(`${BASE_V1}/media${qs(params)}`),
  damStats: () => req(`${BASE_V1}/media/dam-stats`),
  tagMediaAsset: (id, b) => req(`${BASE_V1}/media/${id}/tag`, { method: 'POST', body: b }),
  createMediaFolder: (b) => req(`${BASE_V1}/media/folders`, { method: 'POST', body: b }),
  uploadMediaJson: (b) => req(`${BASE_V1}/media/upload`, { method: 'POST', body: b }),
  uploadMediaFile: async (file, resourceType = 'Images', folderPath = '/', description = '') => {
    const fd = new FormData()
    fd.append('file', file)
    fd.append('resourceType', resourceType)
    fd.append('folderPath', folderPath)
    if (description) fd.append('description', description)
    const headers = {}
    const apiKey = getApiKey()
    if (apiKey) headers['X-Api-Key'] = apiKey
    const res = await fetch(`${BASE_V1}/media/upload-file`, { method: 'POST', credentials: 'same-origin', headers, body: fd })
    const data = await res.json().catch(() => null)
    if (!res.ok) throw new Error(data?.error || `Lỗi upload HTTP ${res.status}`)
    return { data }
  },
  updateMediaAsset: (id, b) => req(`${BASE_V1}/media/${id}`, { method: 'PUT', body: b }),
  deleteMediaAsset: (id) => req(`${BASE_V1}/media/${id}`, { method: 'DELETE' }),

  // Wave 5: System Portal
  portalAbout: () => req(`${BASE_V1}/portal/about`),
  portalContact: () => req(`${BASE_V1}/portal/contact`),
  portalBizIndex: () => req(`${BASE_V1}/portal/biz-index`),
  tryRawGet: (path) => req(path),

  // Wave 6: Bảng giá quy cách (Mst_SpecPrice) & Nhãn trường mở rộng (Product_CustomField)
  specPrices: (params = {}) => req(`${BASE_V1}/spec-prices${qs(params)}`),
  specPrice: (id) => req(`${BASE_V1}/spec-prices/${id}`),
  resolveSpecPrice: (params = {}) => req(`${BASE_V1}/spec-prices/resolve${qs(params)}`),
  saveSpecPrice: (b) => req(`${BASE_V1}/spec-prices`, { method: 'POST', body: b }),
  updateSpecPrice: (id, b) => req(`${BASE_V1}/spec-prices/${id}`, { method: 'PUT', body: b }),
  deleteSpecPrice: (id) => req(`${BASE_V1}/spec-prices/${id}`, { method: 'DELETE' }),
  productCustomFields: () => req(`${BASE_V1}/product-custom-fields`),
  updateProductCustomField: (code, b) => req(`${BASE_V1}/product-custom-fields/${encodeURIComponent(code)}`, { method: 'PUT', body: b }),

  // Unified Masters CRUD + Pagination
  masters: (entity, params = {}) => req(`${BASE_V1}/masters/${encodeURIComponent(entity)}${qs(params)}`),
  createMaster: (entity, b) => req(`${BASE_V1}/masters/${encodeURIComponent(entity)}`, { method: 'POST', body: b }),
  updateMaster: (entity, key, b) => req(`${BASE_V1}/masters/${encodeURIComponent(entity)}/${encodeURIComponent(key)}`, { method: 'PUT', body: b }),
  deleteMaster: (entity, key) => req(`${BASE_V1}/masters/${encodeURIComponent(entity)}/${encodeURIComponent(key)}`, { method: 'DELETE' }),

  // Audit Trail & Field Diff
  auditTrail: (params = {}) => req(`${BASE_V1}/audit-trail${qs(params)}`),
  auditDiff: (entryId) => req(`${BASE_V1}/audit-trail/${entryId}/diff`),
  auditRestorePreview: (entryId) => req(`${BASE_V1}/audit-trail/${entryId}/restore-preview`, { method: 'POST', body: {} }),
  auditRestoreApply: (entryId) => req(`${BASE_V1}/audit-trail/${entryId}/restore`, { method: 'POST', body: {} }),

  // Export Excel & PDF
  exportPimExcel: () => downloadFile(`${BASE_V1}/export/pim.xlsx`, {}, 'MiniPIM-Catalog.xlsx'),
  exportPimPdf: () => downloadFile(`${BASE_V1}/export/pim.pdf`, {}, 'MiniPIM-Catalog.pdf'),
  exportMasterExcel: (entity) => downloadFile(`${BASE_V1}/export/masters/${encodeURIComponent(entity)}.xlsx`, {}, `MiniPIM-${entity}.xlsx`),
  exportMasterPdf: (entity) => downloadFile(`${BASE_V1}/export/masters/${encodeURIComponent(entity)}.pdf`, {}, `MiniPIM-${entity}.pdf`),
  exportProductSpecPdf: (id) => downloadFile(`${BASE_V1}/export/products/${id}/spec.pdf`, {}, `MiniPIM-Spec-${id}.pdf`),
  exportTableExcel: (payload) => downloadFile(`${BASE_V1}/export/table.xlsx`, { method: 'POST', body: payload }, payload?.fileName || 'minipim-table.xlsx'),
  exportTablePdf: (payload) => downloadFile(`${BASE_V1}/export/table.pdf`, { method: 'POST', body: payload }, payload?.fileName || 'minipim-table.pdf')
}

export const fmtMoney = (n) => Number(n ?? 0).toLocaleString('vi-VN') + ' ₫'
export const fmtNumber = (n) => Number(n ?? 0).toLocaleString('vi-VN')
export const fmtDate = (s) => s ? new Date(s).toLocaleDateString('vi-VN') : '—'
export const fmtDateTime = (s) => s ? new Date(s).toLocaleString('vi-VN') : '—'
export function parseJsonSafe(s, fallback) {
  if (!s) return fallback
  try { return JSON.parse(s) } catch { return fallback }
}

const MEDIA_SPLIT_RX = /(?:\r?\n|;\s*(?=https?:|data:|\/)|(?<!base64),\s*(?=https?:|data:|\/))/i

export function splitMediaUrls(raw) {
  if (!raw) return []
  if (Array.isArray(raw)) return raw.map(x => String(x || '').trim()).filter(Boolean)
  const s = String(raw).trim()
  if (!s) return []
  if (s.startsWith('[')) {
    try {
      const arr = JSON.parse(s)
      if (Array.isArray(arr)) return arr.map(x => String(x || '').trim()).filter(Boolean)
    } catch { /* fallback to regex split */ }
  }
  return s.split(MEDIA_SPLIT_RX).map(x => x.trim()).filter(Boolean)
}

export function buildProductSvgDataUrl(code = 'SKU', name = 'Sản phẩm', hex = '#059669') {
  const safeCode = String(code || 'SKU').replace(/[<>&"']/g, '').slice(0, 22)
  const safeName = String(name || safeCode).replace(/[<>&"']/g, '').slice(0, 24)
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="320" height="200" viewBox="0 0 320 200"><defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0%" stop-color="${hex}"/><stop offset="100%" stop-color="#0f172a"/></linearGradient></defs><rect width="320" height="200" rx="14" fill="url(#g)"/><rect x="12" y="12" width="296" height="176" rx="10" fill="none" stroke="rgba(255,255,255,0.24)" stroke-width="1.5"/><text x="24" y="46" font-family="sans-serif" font-size="11" font-weight="700" fill="#a7f3d0">VINACORE PIM</text><text x="24" y="100" font-family="sans-serif" font-size="17" font-weight="800" fill="#ffffff">${safeName}</text><text x="24" y="130" font-family="monospace" font-size="13" fill="#e2e8f0">${safeCode}</text></svg>`
  return `data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`
}

export function readFileAsDataUrl(file) {
  return new Promise((resolve, reject) => {
    const reader = new FileReader()
    reader.onload = () => resolve(String(reader.result || ''))
    reader.onerror = () => reject(new Error('Không đọc được tệp đã chọn.'))
    reader.readAsDataURL(file)
  })
}

export const MASTER_BRANDS = [
  { code: 'VINACORE', name: 'VinaCore AutoParts' },
  { code: 'CASTROL', name: 'Castrol' },
  { code: 'DENSO', name: 'Denso' },
  { code: 'GS', name: 'GS Battery' },
  { code: 'OSRAM', name: 'Osram' },
  { code: 'BREMBO', name: 'Brembo' },
  { code: 'GATES', name: 'Gates' },
  { code: 'MICHELIN', name: 'Michelin' },
  { code: 'BOSCH', name: 'Bosch' },
  { code: 'NGK', name: 'NGK' }
]

export const MASTER_UOMS = [
  { code: 'cái', name: 'Cái / Chiếc' },
  { code: 'bộ', name: 'Bộ' },
  { code: 'lít', name: 'Lít' },
  { code: 'gói', name: 'Gói / Combo' },
  { code: 'hộp', name: 'Hộp' },
  { code: 'thùng', name: 'Thùng' },
  { code: 'can 4L', name: 'Can 4 Lít' },
  { code: 'kg', name: 'Kilogram' },
  { code: 'lần', name: 'Lần (Dịch vụ)' }
]

export const MASTER_VAT_RATES = [
  { code: 'VAT10', name: 'VAT 10%' },
  { code: 'VAT8', name: 'VAT 8%' },
  { code: 'VAT5', name: 'VAT 5%' },
  { code: 'VAT0', name: 'VAT 0%' },
  { code: 'KCT', name: 'Không chịu thuế' }
]

export const PIM_AUDIT_FIELD_LABELS = {
  Code: 'Mã SKU hệ thống',
  ProductCodeUser: 'Mã SKU người dùng',
  Name: 'Tên hàng hóa',
  ProductNameEn: 'Tên tiếng Anh',
  ProductType: 'Loại hàng hóa',
  ProductLevelSys: 'Cấp hệ thống',
  GroupId: 'ID Nhóm hàng',
  BrandCode: 'Mã nhãn hiệu',
  BrandName: 'Tên nhãn hiệu',
  Uom: 'Đơn vị tính',
  ValConvert: 'Hệ số quy đổi',
  Barcode: 'Mã vạch (Barcode)',
  VatRateCode: 'Mã thuế VAT',
  Gtin: 'Mã GTIN',
  CostPrice: 'Giá mua / vốn',
  SalePrice: 'Giá bán niêm yết',
  FlagSell: 'Cho phép bán',
  FlagBuy: 'Cho phép mua',
  QtyMinSt: 'Tồn tối thiểu',
  QtyEffSt: 'Tồn tối ưu',
  QtyMaxSt: 'Tồn tối đa',
  FlagSerial: 'Quản lý Serial',
  FlagLot: 'Quản lý Lô (LOT)',
  FlagFg: 'Là thành phẩm',
  ProductStd: 'Tiêu chuẩn chất lượng',
  ProductExpiry: 'Hạn sử dụng',
  ProductQuyCach: 'Quy cách đóng gói',
  ProductOrigin: 'Xuất xứ',
  Description: 'Mô tả sản phẩm',
  Status: 'Trạng thái kinh doanh',
  ApprovalStatus: 'Trạng thái phê duyệt',
  WeightGram: 'Trọng lượng (gram)',
  LengthCm: 'Chiều dài (cm)',
  WidthCm: 'Chiều rộng (cm)',
  HeightCm: 'Chiều cao (cm)',
  CustomField1: 'Trường mở rộng 1',
  CustomField2: 'Trường mở rộng 2',
  CustomField3: 'Trường mở rộng 3',
  CustomField4: 'Trường mở rộng 4',
  CustomField5: 'Trường mở rộng 5',
  SpecCode: 'Mã SKU bảng giá',
  SpecName: 'Tên hàng bảng giá',
  UnitCode: 'ĐVT quy cách',
  AreaCode: 'Khu vực áp dụng',
  CustomerGrpCode: 'Nhóm khách hàng',
  BuyPrice: 'Giá nhập quy cách',
  SellPrice: 'Giá bán quy cách',
  CurrencyCode: 'Loại tiền tệ',
  DiscountVnd: 'Chiết khấu (VNĐ)',
  EffectDTimeStart: 'Hiệu lực từ ngày',
  EffectDTimeEnd: 'Hiệu lực đến ngày',
  Remark: 'Ghi chú bảng giá',
  FlagActive: 'Hiệu lực áp dụng',
  AllowBelowCostOverride: 'Ngoại lệ bán dưới giá vốn',
  ProductCode: 'Mã thành phẩm BOM',
  ComponentCount: 'Số thành phần BOM',
  TotalBuyAmount: 'Tổng giá vốn BOM',
  TotalSellAmount: 'Tổng giá bán BOM',
  ComponentsSummary: 'Danh sách thành phần BOM',
  SkuCode: 'Mã biến thể (SKU)',
  Color: 'Màu sắc',
  Size: 'Kích thước',
  SpecLabel: 'Nhãn quy cách',
  StockQty: 'Tồn kho biến thể'
}

export function mapAuditEntryForDrawer(entry) {
  if (!entry) return null
  return {
    id: entry.id,
    actionLabel: entry.actionLabel || entry.action || 'Cập nhật',
    actor: entry.actor || 'Hệ thống',
    actorRole: entry.actorRole || '',
    timestamp: entry.createdAtUtc || entry.timestamp || '',
    note: entry.summary || entry.note || '',
    before: entry.before || parseJsonSafe(entry.beforeJson, {}),
    after: entry.after || parseJsonSafe(entry.afterJson, {})
  }
}
