import React, { useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { api, fmtMoney } from '../api'
import { Field, Modal } from '../components/UiKit'
import { useVinaPageExport } from '../vinacore-ui/index.js'

const SCREEN_GROUPS = [
  {
    module: 'Khách hàng & Đối tác',
    spaRoute: '/customers',
    apiEndpoint: '/api/v1/customers',
    screens: [
      {
        file: 'BindDataMst_Customer',
        desc: 'Danh sách, tìm kiếm, phân trang & xuất dữ liệu khách hàng',
        fields: ['CustomerCode', 'CustomerName', 'CustomerType', 'CustomerMobilePhone', 'CustomerEmail', 'TaxCode', 'FlagDealer', 'FlagActive'],
        columns: [
          { label: 'Mã KH', key: 'customerCode', mono: true },
          { label: 'Tên khách hàng', key: 'customerName' },
          { label: 'Loại', key: 'customerType' },
          { label: 'Điện thoại', key: 'customerMobilePhone' },
          { label: 'Khu vực', key: 'areaName' }
        ]
      },
      { file: 'CreateCustomer', desc: 'Tạo mới hồ sơ khách hàng & kiểm tra trùng SĐT/Email/MST', fields: ['CustomerCode', 'CustomerName', 'CustomerType', 'CustomerMobilePhone', 'ContactEmail', 'Mst', 'ProvinceCode', 'DistrictCode', 'WardCode'] },
      { file: 'UpdateCustomer', desc: 'Cập nhật hồ sơ khách hàng & giữ toàn vẹn trường động', fields: ['CustomerCode', 'CustomerName', 'ListOfCustDynamicFieldValue', 'InvoiceCustomerName', 'InvoiceOrgName'] },
      { file: 'MainInformation', desc: 'Thông tin định danh, địa bàn, 6 cờ vai trò khách hàng', fields: ['FlagDealer', 'FlagSupplier', 'FlagShipper', 'FlagEndUser', 'FlagBank', 'FlagInsurrance'] },
      { file: 'AdditionalInformation', desc: 'Pháp lý, ngân hàng, hóa đơn & trường động bổ sung', fields: ['GovIdType', 'GovIdCardNo', 'BankCode', 'BankAccountNo', 'InvoiceEmailSend'] },
      { file: 'CustomerQuickModals', desc: 'Popup thêm nhanh khu vực, nhóm KH, nguồn KH, trường động', fields: ['AreaCode', 'CustomerGrpCode', 'CustomerSourceCode', 'DynamicField'] }
    ]
  },
  {
    module: 'Sản phẩm, Phân cấp L2PRD & BOM',
    spaRoute: '/products',
    apiEndpoint: '/api/v1/products',
    screens: [
      {
        file: 'BindDataMst_Product',
        desc: 'Danh sách SKU, Workflow phê duyệt, lọc đa tiêu chí & thao tác hàng loạt',
        fields: ['Code', 'ProductCodeUser', 'Name', 'ProductType', 'GroupId', 'BrandCode', 'Uom', 'CostPrice', 'SalePrice', 'ApprovalStatus', 'CompletenessScore'],
        columns: [
          { label: 'Mã SKU', key: 'code', mono: true },
          { label: 'Tên hàng hóa', key: 'name' },
          { label: 'Loại', key: 'productType' },
          { label: 'ĐVT', key: 'uom' },
          { label: 'Giá bán', key: 'salePrice', money: true },
          { label: 'Duyệt', key: 'approvalStatus' }
        ]
      },
      { file: 'ProductInformation', desc: 'Tạo mới hàng hóa, đơn vị quy đổi L2PRD & thuộc tính', fields: ['ProductCodeUser', 'Name', 'ProductType', 'GroupId', 'Uom', 'Units', 'Attributes'] },
      { file: 'ProductInformation_Update', desc: 'Cập nhật hàng hóa, ma trận biến thể & thông số logistics', fields: ['WeightGram', 'LengthCm', 'WidthCm', 'HeightCm', 'QtyMinSt', 'QtyMaxSt', 'Variants'] },
      { file: 'LoadDataHierarchy', desc: 'Cây phân cấp hàng hóa ROOTPRD / BASEPRD / L2PRD', spaRoute: '/hierarchy?tab=tree', apiEndpoint: '/api/v1/products/load-data', fields: ['ProductCodeRoot', 'ProductCodeBase', 'ProductLevelSys', 'ValConvert'] },
      { file: 'GetBOMLookup', desc: 'Tra cứu định mức BOM đa cấp & tổng hợp giá thành roll-up', spaRoute: '/hierarchy?tab=bom', apiEndpoint: '/api/v1/products/bom-lookup', fields: ['ComponentCode', 'Quantity', 'ScrapPct', 'RolledUpCost', 'MarginPct'] },
      { file: 'ProductIngredient', desc: 'Cấu hình thành phần BOM, tỷ lệ hao hụt & chặn chu trình DFS', spaRoute: '/hierarchy?tab=bom', fields: ['ProductCodeParent', 'ComponentCode', 'Quantity', 'ScrapPct'] },
      { file: 'ProductOtherInformation', desc: 'Thông số kỹ thuật, xuất xứ, Serial/LOT & hướng dẫn', spaRoute: '/hierarchy?tab=other', fields: ['ProductOrigin', 'ProductStd', 'FlagSerial', 'FlagLot', 'ProductUserGuide'] },
      { file: 'SearchProduct', desc: 'Tìm kiếm hàng hóa thành phần đa tiêu chí', spaRoute: '/hierarchy?tab=bom', apiEndpoint: '/api/v1/products/search-ingredient', fields: ['q', 'productGrpCode', 'ckbproduct', 'ckbcombo', 'lstattribute'] }
    ]
  },
  {
    module: 'Đơn đặt hàng đại lý & Bảng giá',
    spaRoute: '/orders',
    apiEndpoint: '/api/v1/order-pos',
    screens: [
      {
        file: 'BindDataOrd_Ord_OrderPO',
        desc: 'Quản lý đơn PO đại lý, chiết khấu, VAT & công nợ',
        fields: ['OrderPoNo', 'OrderDate', 'DealerCode', 'AreaCode', 'TotalValOrdActual', 'TotalVatAmount', 'TotalPriceAfterDiscount', 'OrdStatus'],
        columns: [
          { label: 'Số PO', key: 'orderPoNo', mono: true },
          { label: 'Đại lý', key: 'dealerSubName' },
          { label: 'Khu vực', key: 'areaName' },
          { label: 'Sau CK', key: 'totalPriceAfterDiscount', money: true },
          { label: 'Trạng thái', key: 'ordStatus' }
        ]
      },
      {
        file: 'Mst_SpecPrice',
        desc: 'Bảng giá quy cách theo ĐVT, khu vực, nhóm KH & ngày hiệu lực',
        spaRoute: '/spec-prices',
        apiEndpoint: '/api/v1/spec-prices',
        fields: ['SpecCode', 'UnitCode', 'AreaCode', 'CustomerGrpCode', 'BuyPrice', 'SellPrice', 'DiscountVnd', 'EffectDTimeStart', 'EffectDTimeEnd']
      }
    ]
  },
  {
    module: 'Danh mục Master nền & Địa giới hành chính',
    spaRoute: '/master-data?tab=areas',
    apiEndpoint: '/api/v1/areas',
    screens: [
      { file: 'Mst_Area', desc: 'Cây địa bàn / khu vực thị trường', spaRoute: '/master-data?tab=areas', apiEndpoint: '/api/v1/areas', fields: ['AreaCode', 'AreaName', 'AreaCodeParent', 'AreaLevel', 'AreaBUPattern'] },
      { file: 'Mst_CustomerGroup', desc: 'Danh mục nhóm khách hàng', spaRoute: '/master-data?tab=cgroups', apiEndpoint: '/api/v1/customer-groups', fields: ['CustomerGrpCode', 'CustomerGrpName', 'CustomerGrpLevel'] },
      { file: 'Mst_CustomerSource', desc: 'Danh mục nguồn khách hàng', spaRoute: '/master-data?tab=csources', apiEndpoint: '/api/v1/customer-sources', fields: ['CustomerSourceCode', 'CustomerSourceName', 'CustomerSourceLevel'] },
      { file: 'Mst_Province', desc: 'Danh mục Tỉnh / Thành phố', spaRoute: '/master-data?tab=provinces', apiEndpoint: '/api/v1/provinces', fields: ['ProvinceCode', 'ProvinceName', 'DistrictCount'] },
      { file: 'Mst_District', desc: 'Danh mục Quận / Huyện', spaRoute: '/master-data?tab=districts', apiEndpoint: '/api/v1/districts', fields: ['DistrictCode', 'ProvinceCode', 'DistrictName'] },
      { file: 'Mst_Ward', desc: 'Danh mục Phường / Xã', spaRoute: '/master-data?tab=wards', apiEndpoint: '/api/v1/wards', fields: ['WardCode', 'ProvinceCode', 'DistrictCode', 'WardName'] },
      { file: 'Mst_GovIDType', desc: 'Danh mục loại giấy tờ pháp lý', spaRoute: '/master-data?tab=gov', apiEndpoint: '/api/v1/gov-id-types', fields: ['GovIdType', 'GovIdTypeName', 'Remark'] }
    ]
  },
  {
    module: 'Kho Media DAM & Phân phối Đa kênh / BI',
    spaRoute: '/media',
    apiEndpoint: '/api/v1/media',
    screens: [
      { file: 'MediaConnector', desc: 'Media Connector API (Init, GetFolders, GetFiles, Rename, Delete)', fields: ['ResourceType', 'FolderPath', 'FileName', 'SizeBytes'] },
      { file: 'MediaStandalone', desc: 'Trình quản lý thư mục & tải tệp độc lập', fields: ['Images', 'Files', 'Upload', 'CreateFolder'] },
      { file: 'MediaSinglePicker', desc: 'Hộp thoại chọn 1 tài nguyên ảnh/tệp', fields: ['UrlPath', 'ThumbUrl'] },
      { file: 'MediaMultiPicker', desc: 'Hộp thoại chọn nhiều tài nguyên ảnh/tệp', fields: ['ProductImagePathList', 'ProductFilePathList'] },
      { file: 'ChannelSyndicationAndBI', desc: 'Báo cáo BI độ hoàn thiện, giá thành BOM & đồng bộ đa kênh', spaRoute: '/reports', apiEndpoint: '/api/v1/syndication/readiness', fields: ['CompletenessScore', 'MarginPct', 'ChannelCode', 'ReadinessStatus'] },
      { file: 'AuditTrailInspector', desc: 'Nhật ký kiểm toán thay đổi cấp trường (Field Diff, Before/After JSON & Dry-Run Restore)', spaRoute: '/audit-trail', apiEndpoint: '/api/v1/audit-trail', fields: ['EntityType', 'EntityCode', 'ActionLabel', 'Actor', 'ChangedFieldCount', 'BeforeJson', 'AfterJson'] }
    ]
  },
  {
    module: 'Cổng hệ thống & Tra cứu tích hợp',
    spaRoute: '/portal?tab=about',
    apiEndpoint: '/api/v1/portal/about',
    screens: [
      { file: 'PortalGateway', desc: 'Cổng tra cứu API nghiệp vụ & tích hợp hệ sinh thái', spaRoute: '/portal?tab=biz', apiEndpoint: '/api/v1/portal/biz-index', fields: ['ServiceName', 'AuthScheme', 'EndpointGroups'] },
      { file: 'PortalAbout', desc: 'Thông tin nền tảng, phiên bản & thống kê dữ liệu', spaRoute: '/portal?tab=about', apiEndpoint: '/api/v1/portal/about', fields: ['ApplicationName', 'Version', 'DatabaseProvider', 'Stats'] },
      { file: 'PortalContact', desc: 'Danh bạ hỗ trợ kỹ thuật & chi nhánh', spaRoute: '/portal?tab=contact', apiEndpoint: '/api/v1/portal/contact', fields: ['CompanyName', 'Hotline', 'SupportEmail', 'Branches'] }
    ]
  }
]

function ScreenSchemaPreview({ screen, group, onClose }) {
  const endpoint = screen.apiEndpoint || group.apiEndpoint || '/api/v1/products'
  const [loading, setLoading] = useState(true)
  const [err, setErr] = useState('')
  const [payload, setPayload] = useState(null)

  React.useEffect(() => {
    let alive = true
    setLoading(true)
    setErr('')
    api.tryRawGet(endpoint)
      .then(r => { if (alive) setPayload(r.data) })
      .catch(e => { if (alive) setErr(e.message) })
      .finally(() => { if (alive) setLoading(false) })
    return () => { alive = false }
  }, [endpoint])

  const sampleRows = useMemo(() => {
    if (!payload) return []
    if (Array.isArray(payload)) return payload.slice(0, 6)
    if (Array.isArray(payload.items)) return payload.items.slice(0, 6)
    if (Array.isArray(payload.lstPrdBase)) return payload.lstPrdBase.slice(0, 6)
    if (Array.isArray(payload.data)) return payload.data.slice(0, 6)
    return []
  }, [payload])

  const inferredCols = useMemo(() => {
    if (screen.columns?.length) return screen.columns
    if (sampleRows.length === 0) return []
    return Object.keys(sampleRows[0]).slice(0, 6).map(k => ({ label: k, key: k }))
  }, [screen.columns, sampleRows])

  const spa = screen.spaRoute || group.spaRoute

  return (
    <Modal
      title={`Schema & Dữ liệu Live: ${screen.file}`}
      onClose={onClose}
      xl
      footer={
        <>
          <span className="muted" style={{ marginRight: 'auto', fontSize: 12 }}>
            API nguồn: <span className="mono">{endpoint}</span>
          </span>
          <Link className="btn ghost" to={spa}>Mở màn hình React đầy đủ</Link>
          <button type="button" className="btn gray" onClick={onClose}>Đóng</button>
        </>
      }
    >
      <div style={{ marginBottom: 12 }}>
        <div className="muted" style={{ marginBottom: 8 }}>{screen.desc}</div>
        <div style={{ display: 'flex', flexWrap: 'wrap', gap: 6 }}>
          {(screen.fields || []).map(f => (
            <span key={f} className="pill mono" style={{ fontSize: 11.5 }}>{f}</span>
          ))}
        </div>
      </div>

      {loading && <p className="muted">Đang tải dữ liệu thật từ {endpoint}…</p>}
      {err && <div className="flash err">{err}</div>}

      {!loading && !err && sampleRows.length > 0 && (
        <div className="table-wrap" style={{ border: '1px solid var(--border)', borderRadius: 8 }}>
          <table>
            <thead>
              <tr>
                {inferredCols.map(c => <th key={c.key}>{c.label}</th>)}
              </tr>
            </thead>
            <tbody>
              {sampleRows.map((row, idx) => (
                <tr key={idx}>
                  {inferredCols.map(c => {
                    const v = row[c.key]
                    const display = c.money
                      ? fmtMoney(v)
                      : typeof v === 'object' && v !== null
                        ? JSON.stringify(v)
                        : String(v ?? '—')
                    return <td key={c.key} className={c.mono ? 'mono' : ''}>{display}</td>
                  })}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {!loading && !err && sampleRows.length === 0 && payload && (
        <pre style={{ background: '#0f172a', color: '#e2e8f0', padding: 14, borderRadius: 10, overflowX: 'auto', fontSize: 12, maxHeight: 340, margin: 0 }}>
          {JSON.stringify(payload, null, 2)}
        </pre>
      )}
    </Modal>
  )
}

export default function ScreensCatalogPage() {
  const [q, setQ] = useState('')
  const [previewCtx, setPreviewCtx] = useState(null)

  const filteredGroups = useMemo(() => {
    const kw = q.trim().toLowerCase()
    if (!kw) return SCREEN_GROUPS
    return SCREEN_GROUPS
      .map(g => ({
        ...g,
        screens: g.screens.filter(s =>
          s.file.toLowerCase().includes(kw) ||
          s.desc.toLowerCase().includes(kw) ||
          g.module.toLowerCase().includes(kw))
      }))
      .filter(g => g.screens.length > 0)
  }, [q])

  const totalCount = useMemo(() => SCREEN_GROUPS.reduce((s, g) => s + g.screens.length, 0), [])

  useVinaPageExport({
    title: 'Danh mục Màn hình Nghiệp vụ (React SPA)',
    onExportExcel: () => {
      const flat = filteredGroups.flatMap(g =>
        g.screens.map(s => [g.module, s.file, s.desc, s.spaRoute || g.spaRoute, s.apiEndpoint || g.apiEndpoint, (s.fields || []).join(', ')])
      )
      return api.exportTableExcel({
        title: 'Danh mục Tất cả Màn hình Nghiệp vụ MiniPIM',
        fileName: 'MiniPIM-Screens-Catalog.xlsx',
        headers: ['Phân hệ', 'Mã màn hình', 'Mô tả nghiệp vụ', 'Route SPA', 'API Endpoint', 'Các trường dữ liệu'],
        rows: flat
      })
    },
    onExportPdf: () => {
      const flat = filteredGroups.flatMap(g =>
        g.screens.map(s => [g.module, s.file, s.desc, s.spaRoute || g.spaRoute, s.apiEndpoint || g.apiEndpoint])
      )
      return api.exportTablePdf({
        title: 'DANH MỤC MÀN HÌNH NGHIỆP VỤ MINIPIM (REACT SPA)',
        fileName: 'MiniPIM-Screens-Catalog.pdf',
        headers: ['Phân hệ', 'Màn hình', 'Mô tả', 'Route SPA', 'API'],
        rows: flat
      })
    }
  }, [filteredGroups])

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Danh mục Màn hình Nghiệp vụ (100% React SPA)</h1>
          <div className="muted" style={{ fontSize: 12 }}>
            Toàn bộ {totalCount}/{totalCount} màn hình nghiệp vụ vận hành thuần React SPA với dữ liệu DB thật, kiểm tra schema trực tiếp và xuất Excel/PDF
          </div>
        </div>
        <div className="sp" />
        <span className="badge success">100% Pure React ({totalCount} màn hình)</span>
      </div>

      <div className="card">
        <Field label="Tìm nhanh màn hình hoặc chức năng">
          <input
            value={q}
            onChange={e => setQ(e.target.value)}
            placeholder="Nhập tên màn hình (VD: Mst_Customer, Mst_Area, GetBOM, Syndication...)"
          />
        </Field>
      </div>

      {filteredGroups.map(g => (
        <div className="card" key={g.module}>
          <div className="card-header">
            <div>
              <h2 className="card-title">{g.module}</h2>
              <div className="muted">{g.screens.length} màn hình</div>
            </div>
            <div style={{ display: 'flex', gap: 8 }}>
              <Link className="btn sm" to={g.spaRoute}>Mở phân hệ trong SPA</Link>
            </div>
          </div>

          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Màn hình nghiệp vụ</th>
                  <th>Chức năng &amp; Schema trường</th>
                  <th>Trạng thái</th>
                  <th className="right">Truy cập</th>
                </tr>
              </thead>
              <tbody>
                {g.screens.map(s => {
                  const spa = s.spaRoute || g.spaRoute
                  return (
                    <tr key={s.file}>
                      <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{s.file}</td>
                      <td>
                        <div>{s.desc}</div>
                        <div className="muted" style={{ fontSize: 11 }}>{(s.fields || []).slice(0, 5).join(' · ')}</div>
                      </td>
                      <td><span className="badge success">React Native</span></td>
                      <td className="right">
                        <div style={{ display: 'inline-flex', gap: 6 }}>
                          <Link className="btn ghost sm" to={spa}>Mở SPA</Link>
                          <button type="button" className="btn sm" onClick={() => setPreviewCtx({ screen: s, group: g })}>
                            Xem Schema &amp; Live Data
                          </button>
                        </div>
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        </div>
      ))}

      {previewCtx && (
        <ScreenSchemaPreview
          screen={previewCtx.screen}
          group={previewCtx.group}
          onClose={() => setPreviewCtx(null)}
        />
      )}
    </>
  )
}
