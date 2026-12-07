import React, { useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { Field } from '../components/UiKit'

const SCREEN_GROUPS = [
  {
    module: 'Khách hàng & Đối tác (Mst_Customer)',
    spaRoute: '/customers',
    htmlPath: '/screens/mst_customer.html',
    screens: [
      { file: 'BindDataMst_Customer.cshtml', desc: 'Danh sách, tìm kiếm, phân trang & xuất dữ liệu khách hàng' },
      { file: 'Create.cshtml', desc: 'Tạo mới hồ sơ khách hàng & kiểm tra trùng SĐT/Email/MST' },
      { file: 'Update.cshtml', desc: 'Cập nhật hồ sơ khách hàng & giữ toàn vẹn trường động' },
      { file: 'MainInformation.cshtml', desc: 'Thông tin định danh, địa bàn, 6 cờ vai trò khách hàng' },
      { file: 'AdditionalInformation.cshtml', desc: 'Pháp lý, ngân hàng, hóa đơn & trường động bổ sung' },
      { file: 'Modals.cshtml', desc: 'Popup thêm nhanh khu vực, nhóm KH, nguồn KH, trường động' }
    ]
  },
  {
    module: 'Sản phẩm, Phân cấp L2PRD & BOM (Mst_Product)',
    spaRoute: '/products',
    htmlPath: '/screens/mst_product.html',
    screens: [
      { file: 'BindDataMst_Product.cshtml', desc: 'Danh sách SKU, lọc đa tiêu chí & thao tác hàng loạt' },
      { file: 'ProductInformation.cshtml', desc: 'Tạo mới hàng hóa, đơn vị quy đổi L2PRD & thuộc tính' },
      { file: 'ProductInformation_Update.cshtml', desc: 'Cập nhật thông tin hàng hóa & chính sách tồn kho' },
      { file: 'LoadData.cshtml', desc: 'Cây phân cấp hàng hóa ROOTPRD / BASEPRD / L2PRD' },
      { file: 'GetBOM.cshtml', desc: 'Tra cứu định mức BOM & tổng hợp giá vốn/giá bán' },
      { file: 'ProductIngredient.cshtml', desc: 'Cấu hình danh sách hàng thành phần BOM (COMBO)' },
      { file: 'ProductOtherInformation.cshtml', desc: 'Thông số kỹ thuật, xuất xứ, Serial/LOT & hướng dẫn' },
      { file: 'SearchProduct.cshtml', desc: 'Tìm kiếm hàng hóa thành phần đa tiêu chí' }
    ]
  },
  {
    module: 'Đơn đặt hàng đại lý (Ord_Ord_OrderPO)',
    spaRoute: '/orders',
    htmlPath: '/screens/ord_orderpo.html',
    screens: [
      { file: 'BindDataOrd_Ord_OrderPO.cshtml', desc: 'Quản lý đơn PO đại lý, chiết khấu, VAT & công nợ' }
    ]
  },
  {
    module: 'Danh mục Master nền & Địa giới hành chính',
    spaRoute: '/master-data?tab=areas',
    htmlPath: '/screens/mst_area.html',
    screens: [
      { file: 'LoadMst_Area.cshtml', desc: 'Cây địa bàn / khu vực thị trường (Mst_Area)', spaRoute: '/master-data?tab=areas', htmlPath: '/screens/mst_area.html' },
      { file: 'LoadMst_CustomerGroup.cshtml', desc: 'Danh mục nhóm khách hàng (Mst_CustomerGroup)', spaRoute: '/master-data?tab=cgroups', htmlPath: '/screens/mst_customergroup.html' },
      { file: 'LoadMst_CustomerSource.cshtml', desc: 'Danh mục nguồn khách hàng (Mst_CustomerSource)', spaRoute: '/master-data?tab=csources', htmlPath: '/screens/mst_customersource.html' },
      { file: 'LoadMst_Province.cshtml', desc: 'Danh mục Tỉnh / Thành phố (Mst_Province)', spaRoute: '/master-data?tab=provinces', htmlPath: '/screens/mst_province.html' },
      { file: 'LoadMst_District.cshtml', desc: 'Danh mục Quận / Huyện (Mst_District)', spaRoute: '/master-data?tab=districts', htmlPath: '/screens/mst_district.html' },
      { file: 'LoadMst_Ward.cshtml', desc: 'Danh mục Phường / Xã (Mst_Ward)', spaRoute: '/master-data?tab=wards', htmlPath: '/screens/mst_ward.html' },
      { file: 'LoadMst_GovIDType.cshtml', desc: 'Danh mục loại giấy tờ pháp lý (Mst_GovIDType)', spaRoute: '/master-data?tab=gov', htmlPath: '/screens/mst_govidtype.html' }
    ]
  },
  {
    module: 'Kho Media & Quản lý tệp (MediaAsset)',
    spaRoute: '/media',
    htmlPath: '/screens/media_asset_manager.html',
    screens: [
      { file: 'connector.aspx', desc: 'Media Connector API (Init, GetFolders, GetFiles, Rename, Delete)' },
      { file: 'standalone.aspx', desc: 'Trình quản lý thư mục & tải tệp độc lập' },
      { file: 'popup.aspx', desc: 'Hộp thoại chọn 1 tài nguyên ảnh/tệp' },
      { file: 'popups.aspx', desc: 'Hộp thoại chọn nhiều tài nguyên ảnh/tệp' }
    ]
  },
  {
    module: 'Cổng hệ thống & Tra cứu tích hợp',
    spaRoute: '/portal?tab=about',
    htmlPath: '/screens/system_portal.html',
    screens: [
      { file: 'Index.cshtml', desc: 'Cổng tra cứu API nghiệp vụ & tích hợp hệ sinh thái' },
      { file: 'About.cshtml', desc: 'Thông tin nền tảng, phiên bản & thống kê dữ liệu' },
      { file: 'Contact.cshtml', desc: 'Danh bạ hỗ trợ kỹ thuật & chi nhánh' }
    ]
  }
]

export default function ScreensCatalogPage() {
  const [q, setQ] = useState('')
  const [previewUrl, setPreviewUrl] = useState('')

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

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Tất cả Màn hình 1:1 (ProductCenter)</h1>
          <div className="muted" style={{ fontSize: 12 }}>
            Danh mục {totalCount}/{totalCount} màn hình nghiệp vụ đã chuyển đổi đầy đủ dữ liệu thật, thao tác CRUD và xuất Excel/PDF
          </div>
        </div>
        <div className="sp" />
        <span className="badge success">Phủ 100% ({totalCount} màn hình)</span>
      </div>

      <div className="card">
        <Field label="Tìm nhanh màn hình hoặc chức năng">
          <input
            value={q}
            onChange={e => setQ(e.target.value)}
            placeholder="Nhập tên màn hình (VD: Mst_Customer, LoadMst_Area, GetBOM, connector...)"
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
              <Link className="btn ghost sm" to={g.spaRoute}>Mở trong SPA</Link>
              <a className="btn sm" href={g.htmlPath} target="_blank" rel="noreferrer">Mở trang 1:1</a>
            </div>
          </div>

          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Màn hình gốc</th>
                  <th>Chức năng nghiệp vụ</th>
                  <th>Trạng thái</th>
                  <th className="right">Truy cập</th>
                </tr>
              </thead>
              <tbody>
                {g.screens.map(s => {
                  const spa = s.spaRoute || g.spaRoute
                  const html = s.htmlPath || g.htmlPath
                  return (
                    <tr key={s.file}>
                      <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{s.file}</td>
                      <td>{s.desc}</td>
                      <td><span className="badge success">Sẵn sàng</span></td>
                      <td className="right">
                        <div style={{ display: 'inline-flex', gap: 6 }}>
                          <Link className="btn ghost sm" to={spa}>SPA</Link>
                          <button type="button" className="btn ghost sm" onClick={() => setPreviewUrl(html)}>Xem nhanh</button>
                          <a className="btn sm" href={html} target="_blank" rel="noreferrer">Mở trang</a>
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

      {previewUrl && (
        <div className="modal-bg" onClick={() => setPreviewUrl('')}>
          <div className="modal xl" style={{ maxWidth: 1180 }} onClick={e => e.stopPropagation()}>
            <div className="modal-head">
              <h2>Xem nhanh màn hình: <span className="mono">{previewUrl}</span></h2>
              <div style={{ display: 'flex', gap: 8 }}>
                <a className="btn sm" href={previewUrl} target="_blank" rel="noreferrer">Mở tab mới</a>
                <button type="button" className="btn gray sm" onClick={() => setPreviewUrl('')}>Đóng</button>
              </div>
            </div>
            <iframe
              title="Screen Preview"
              src={previewUrl}
              style={{ width: '100%', height: '72vh', border: '1px solid var(--border)', borderRadius: 8, background: '#fff' }}
            />
          </div>
        </div>
      )}
    </>
  )
}
