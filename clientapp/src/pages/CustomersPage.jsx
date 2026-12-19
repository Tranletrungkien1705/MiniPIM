import React, { useEffect, useMemo, useState } from 'react'
import { api, parseJsonSafe } from '../api'
import { DetailDrawer, Field, Flash, Modal, Pagination, PopupPickerModal, StatusBadge } from '../components/UiKit'
import MediaPickerModal from '../components/MediaPickerModal'
import { useVinaPageExport } from '../vinacore-ui/index.js'

const EMPTY_CUSTOMER = () => ({
  id: 0,
  customerCodeSys: '',
  customerCode: '',
  customerType: 'CANHAN',
  customerGrpCode: '',
  customerGrpName: '',
  customerSourceCode: '',
  customerSourceName: '',
  customerName: '',
  customerNameEn: '',
  customerGender: 'MALE',
  networkNntFullName: 'Demo PIM',
  customerPhoneNo: '',
  customerMobilePhone: '',
  customerEmail: '',
  customerAddress: '',
  provinceCode: '',
  provinceName: '',
  districtCode: '',
  districtName: '',
  wardCode: '',
  wardName: '',
  areaCode: '',
  areaName: '',
  customerDateOfBirth: '',
  govIdType: '',
  govIdTypeName: '',
  govIdCardNo: '',
  govIdCardDate: '',
  govIdCardPlace: '',
  taxCode: '',
  bankCode: '',
  bankName: '',
  bankAccountNo: '',
  representName: '',
  representPosition: '',
  userCodeOwner: 'kien',
  contactName: '',
  contactPhone: '',
  contactEmail: '',
  fax: '',
  facebook: '',
  invoiceCustomerName: '',
  invoiceOrgName: '',
  invoiceCustomerAddress: '',
  invoiceEmailSend: '',
  mst: '',
  flagDealer: '0',
  flagSupplier: '0',
  flagShipper: '0',
  flagEndUser: '1',
  flagBank: '0',
  flagInsurrance: '0',
  flagActive: '1',
  listOfCustDynamicFieldValue: '{}',
  remark: '',
  gln: '',
  coordinates: ''
})

export default function CustomersPage() {
  const [rows, setRows] = useState([])
  const [loading, setLoading] = useState(false)
  const [msg, setMsg] = useState(null)

  // Filters
  const [q, setQ] = useState('')
  const [customerType, setCustomerType] = useState('')
  const [flagActive, setFlagActive] = useState('')
  const [roleFilter, setRoleFilter] = useState('') // flagDealer | flagSupplier | ...
  const [selectedIds, setSelectedIds] = useState([])
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)

  // Modal & Detail Drawer
  const [editingId, setEditingId] = useState(null)
  const [detailCust, setDetailCust] = useState(null)

  const load = async (overrides) => {
    setLoading(true)
    try {
      const effQ = overrides?.q !== undefined ? overrides.q : q
      const effCustomerType = overrides?.customerType !== undefined ? overrides.customerType : customerType
      const effFlagActive = overrides?.flagActive !== undefined ? overrides.flagActive : flagActive
      const effRoleFilter = overrides?.roleFilter !== undefined ? overrides.roleFilter : roleFilter
      const params = { q: effQ.trim(), customerType: effCustomerType, flagActive: effFlagActive }
      if (effRoleFilter) params[effRoleFilter] = '1'
      const r = await api.customers(params)
      setRows(r.data || [])
      setSelectedIds([])
      setPage(1)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
    finally { setLoading(false) }
  }

  useEffect(() => { load() }, [])

  const paged = useMemo(() => rows.slice((page - 1) * pageSize, page * pageSize), [rows, page, pageSize])

  const deleteSelected = async () => {
    if (selectedIds.length === 0) return
    try {
      await api.deleteCustomers(selectedIds)
      setMsg({ ok: true, text: `Đã xóa ${selectedIds.length} khách hàng!` })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const roleBadges = (c) => {
    const out = []
    if (c.flagDealer === '1') out.push('Đại lý')
    if (c.flagSupplier === '1') out.push('NCC')
    if (c.flagShipper === '1') out.push('Giao hàng')
    if (c.flagEndUser === '1') out.push('KH cuối')
    if (c.flagBank === '1') out.push('Ngân hàng')
    if (c.flagInsurrance === '1') out.push('Bảo hiểm')
    return out
  }

  const buildCustomerExportPayload = () => ({
    title: 'DANH MỤC KHÁCH HÀNG',
    subtitle: `Tổng số: ${rows.length} khách hàng`,
    fileName: 'MiniPIM-Mst_Customer',
    headers: ['Mã KH', 'Tên khách hàng', 'Loại', 'SĐT', 'Email', 'Địa chỉ', 'MST', 'Giấy tờ', 'Nhóm KH', 'Nguồn KH', 'Khu vực', 'Tỉnh/TP', 'Trạng thái'],
    rows: rows.map(c => [
      c.customerCode,
      c.customerName,
      c.customerType,
      c.customerMobilePhone || c.customerPhoneNo || '',
      c.customerEmail || c.contactEmail || '',
      c.customerAddress || '',
      c.taxCode || c.mst || '',
      c.govIdType ? `${c.govIdType}${c.govIdCardNo ? ': ' + c.govIdCardNo : ''}` : (c.govIdCardNo || ''),
      c.customerGrpName || c.customerGrpCode || '',
      c.customerSourceName || c.customerSourceCode || '',
      c.areaName || c.areaCode || '',
      c.provinceName || c.provinceCode || '',
      c.flagActive === '1' ? 'Hoạt động' : 'Ngừng'
    ]),
    columnWidths: [14, 28, 10, 14, 22, 24, 14, 18, 18, 16, 16, 16, 12]
  })

  useVinaPageExport({
    title: 'Danh mục Khách hàng & Đối tác',
    onExportExcel: () => api.exportTableExcel(buildCustomerExportPayload()),
    onExportPdf: () => api.exportTablePdf(buildCustomerExportPayload())
  }, [rows])

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Danh mục Khách hàng &amp; Đối tác</h1>
          <div className="muted" style={{ fontSize: 12 }}>Quản lý hồ sơ khách hàng, đại lý, nhà cung cấp, địa bàn và thông tin xuất hóa đơn</div>
        </div>
        <div className="sp" />
        <button className="btn danger sm" disabled={selectedIds.length === 0} onClick={deleteSelected}>Xóa đã chọn ({selectedIds.length})</button>
        <button className="btn" onClick={() => setEditingId(0)}>+ Thêm khách hàng</button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="card">
        <div className="form-grid" style={{ marginBottom: 0 }}>
          <Field label="Từ khóa (Mã / Tên / SĐT / Email)">
            <input value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load()} placeholder="Tìm kiếm khách hàng…" />
          </Field>
          <Field label="Loại khách hàng">
            <select value={customerType} onChange={e => setCustomerType(e.target.value)}>
              <option value="">— Tất cả —</option>
              <option value="CANHAN">Cá nhân (CANHAN)</option>
              <option value="TOCHUC">Tổ chức (TOCHUC)</option>
            </select>
          </Field>
          <Field label="Vai trò">
            <select value={roleFilter} onChange={e => setRoleFilter(e.target.value)}>
              <option value="">— Tất cả vai trò —</option>
              <option value="flagDealer">Đại lý</option>
              <option value="flagSupplier">Nhà cung cấp</option>
              <option value="flagShipper">Đơn vị giao hàng</option>
              <option value="flagEndUser">Khách hàng cuối</option>
              <option value="flagBank">Ngân hàng</option>
              <option value="flagInsurrance">Bảo hiểm</option>
            </select>
          </Field>
          <Field label="Trạng thái">
            <select value={flagActive} onChange={e => setFlagActive(e.target.value)}>
              <option value="">— Tất cả —</option>
              <option value="1">Đang hoạt động</option>
              <option value="0">Ngừng hoạt động</option>
            </select>
          </Field>
          <div style={{ display: 'flex', alignItems: 'flex-end', gap: 6 }}>
            <button className="btn sm" onClick={() => load()}>Tìm kiếm</button>
            <button className="btn gray sm" onClick={() => { setQ(''); setCustomerType(''); setRoleFilter(''); setFlagActive(''); load({ q: '', customerType: '', roleFilter: '', flagActive: '' }) }}>Đặt lại</button>
          </div>
        </div>
      </div>

      <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th style={{ width: 36 }}></th>
                <th>Mã KH</th>
                <th>Tên khách hàng</th>
                <th>Loại</th>
                <th>Nhóm / Nguồn</th>
                <th>Điện thoại / Email</th>
                <th>Địa bàn / Tỉnh TP</th>
                <th>Vai trò</th>
                <th>Trạng thái</th>
                <th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {loading && <tr><td colSpan={10} className="muted center" style={{ padding: 20 }}>Đang tải…</td></tr>}
              {!loading && paged.map(c => (
                <tr key={c.id} className="tr-click" onClick={() => setDetailCust(c)}>
                  <td onClick={e => e.stopPropagation()}><input type="checkbox" checked={selectedIds.includes(c.id)} onChange={() => setSelectedIds(prev => prev.includes(c.id) ? prev.filter(x => x !== c.id) : [...prev, c.id])} /></td>
                  <td className="mono">
                    <span style={{ fontWeight: 700, color: 'var(--brand)' }}>{c.customerCode}</span>
                  </td>
                  <td>
                    <div style={{ fontWeight: 600 }}>{c.customerName}</div>
                    {c.taxCode && <div className="muted" style={{ fontSize: 11.5 }}>MST: {c.taxCode}</div>}
                  </td>
                  <td><span className="pill">{c.customerTypeName || c.customerType}</span></td>
                  <td>
                    <div>{c.customerGrpName || c.customerGrpCode || '—'}</div>
                    <div className="muted" style={{ fontSize: 11.5 }}>{c.customerSourceName || c.customerSourceCode || ''}</div>
                  </td>
                  <td>
                    <div>{c.customerMobilePhone || c.customerPhoneNo || '—'}</div>
                    <div className="muted" style={{ fontSize: 11.5 }}>{c.contactEmail || c.customerEmail || ''}</div>
                  </td>
                  <td>
                    <div>{c.areaName || c.areaCode || '—'}</div>
                    <div className="muted" style={{ fontSize: 11.5 }}>{[c.wardName, c.districtName, c.provinceName].filter(Boolean).join(', ')}</div>
                  </td>
                  <td>
                    <div style={{ display: 'flex', gap: 4, flexWrap: 'wrap' }}>
                      {roleBadges(c).map(rb => <span key={rb} className="badge soft">{rb}</span>)}
                    </div>
                  </td>
                  <td><StatusBadge active={c.flagActive === '1'} /></td>
                  <td className="right" onClick={e => e.stopPropagation()}>
                    <button className="btn ghost sm" onClick={() => setEditingId(c.id)}>Sửa</button>
                  </td>
                </tr>
              ))}
              {!loading && paged.length === 0 && <tr><td colSpan={10} className="muted center" style={{ padding: 24 }}>Không có dữ liệu khách hàng.</td></tr>}
            </tbody>
          </table>
        </div>
        <Pagination total={rows.length} page={page} pageSize={pageSize} onPageChange={setPage} onPageSizeChange={s => { setPageSize(s); setPage(1) }} />
      </div>

      <DetailDrawer
        open={!!detailCust}
        wide
        title={detailCust ? `${detailCust.customerCode} — ${detailCust.customerName}` : ''}
        subtitle={detailCust ? `${detailCust.customerTypeName || detailCust.customerType}${detailCust.taxCode ? ` · MST: ${detailCust.taxCode}` : ''}` : ''}
        badges={detailCust && (
          <>
            <StatusBadge active={detailCust.flagActive === '1'} />
            {roleBadges(detailCust).map(rb => <span key={rb} className="badge soft">{rb}</span>)}
          </>
        )}
        onClose={() => setDetailCust(null)}
        footer={detailCust && (
          <>
            <button className="btn gray" onClick={() => setDetailCust(null)}>Đóng</button>
            <button className="btn" onClick={() => { const id = detailCust.id; setDetailCust(null); setEditingId(id) }}>Chỉnh sửa hồ sơ</button>
          </>
        )}
      >
        {detailCust && (
          <>
            <div className="dl">
              <div className="dl-item"><span className="k">Mã khách hàng</span><span className="v mono">{detailCust.customerCode}</span></div>
              <div className="dl-item"><span className="k">Nhóm khách hàng</span><span className="v">{detailCust.customerGrpName || detailCust.customerGrpCode || '—'}</span></div>
              <div className="dl-item"><span className="k">Nguồn khách hàng</span><span className="v">{detailCust.customerSourceName || detailCust.customerSourceCode || '—'}</span></div>
              <div className="dl-item"><span className="k">Khu vực / Địa bàn</span><span className="v">{detailCust.areaName || detailCust.areaCode || '—'}</span></div>
              <div className="dl-item"><span className="k">Điện thoại di động</span><span className="v mono">{detailCust.customerMobilePhone || detailCust.customerPhoneNo || '—'}</span></div>
              <div className="dl-item"><span className="k">Email</span><span className="v">{detailCust.customerEmail || detailCust.contactEmail || '—'}</span></div>
              <div className="dl-item"><span className="k">Người đại diện</span><span className="v">{detailCust.representName ? `${detailCust.representName} (${detailCust.representPosition || ''})` : '—'}</span></div>
              <div className="dl-item"><span className="k">Người liên hệ</span><span className="v">{detailCust.contactName ? `${detailCust.contactName} · ${detailCust.contactPhone || ''}` : '—'}</span></div>
            </div>

            <div className="section-h">Địa chỉ &amp; Giấy tờ pháp lý</div>
            <div className="dl">
              <div className="dl-item"><span className="k">Địa chỉ đầy đủ</span><span className="v">{[detailCust.customerAddress, detailCust.wardName, detailCust.districtName, detailCust.provinceName].filter(Boolean).join(', ') || '—'}</span></div>
              <div className="dl-item"><span className="k">Giấy tờ pháp lý</span><span className="v">{detailCust.govIdTypeName || detailCust.govIdType || '—'} {detailCust.govIdCardNo ? `· ${detailCust.govIdCardNo}` : ''}</span></div>
              <div className="dl-item"><span className="k">Ngân hàng / Tài khoản</span><span className="v">{detailCust.bankName || detailCust.bankCode || '—'} {detailCust.bankAccountNo ? `· ${detailCust.bankAccountNo}` : ''}</span></div>
              <div className="dl-item"><span className="k">Xuất hóa đơn</span><span className="v">{detailCust.invoiceOrgName || '—'} {detailCust.mst ? `(MST: ${detailCust.mst})` : ''}</span></div>
            </div>

            {detailCust.remark && (
              <>
                <div className="section-h">Ghi chú</div>
                <p className="muted" style={{ margin: 0 }}>{detailCust.remark}</p>
              </>
            )}
          </>
        )}
      </DetailDrawer>

      {editingId !== null && (
        <CustomerEditorModal
          id={editingId}
          onClose={() => setEditingId(null)}
          onSaved={(txt) => { setEditingId(null); setMsg({ ok: true, text: txt }); load() }}
        />
      )}
    </>
  )
}

function CustomerEditorModal({ id, onClose, onSaved }) {
  const isNew = id === 0
  const [tab, setTab] = useState('main') // main | address | legal_dyn
  const [c, setC] = useState(() => EMPTY_CUSTOMER())
  const [loading, setLoading] = useState(!isNew)
  const [saving, setSaving] = useState(false)
  const [err, setErr] = useState('')
  const [dupInfo, setDupInfo] = useState(null)

  // Master data for pickers & cascading
  const [areas, setAreas] = useState([])
  const [custGroups, setCustGroups] = useState([])
  const [custSources, setCustSources] = useState([])
  const [provinces, setProvinces] = useState([])
  const [districts, setDistricts] = useState([])
  const [wards, setWards] = useState([])
  const [govTypes, setGovTypes] = useState([])
  const [dynFields, setDynFields] = useState([])
  const [picker, setPicker] = useState(null) // 'area' | 'cgrp' | 'csrc' | 'province' | 'district' | 'ward' | 'gov'

  useEffect(() => {
    Promise.all([
      api.areas(), api.customerGroups(), api.customerSources(),
      api.provinces(), api.govIdTypes(), api.dynamicFields()
    ]).then(([a, g, s, p, gov, df]) => {
      setAreas(a.data || [])
      setCustGroups(g.data || [])
      setCustSources(s.data || [])
      setProvinces(p.data || [])
      setGovTypes(gov.data || [])
      setDynFields(df.data || [])
    })
  }, [])

  useEffect(() => {
    if (!isNew) {
      setLoading(true)
      api.customer(id).then(r => setC({ ...EMPTY_CUSTOMER(), ...r.data }))
        .catch(e => setErr(e.message))
        .finally(() => setLoading(false))
    }
  }, [id, isNew])

  useEffect(() => {
    if (c.provinceCode) api.districts({ provinceCode: c.provinceCode }).then(r => setDistricts(r.data || []))
    else setDistricts([])
  }, [c.provinceCode])

  useEffect(() => {
    if (c.districtCode) api.wards({ provinceCode: c.provinceCode, districtCode: c.districtCode }).then(r => setWards(r.data || []))
    else setWards([])
  }, [c.provinceCode, c.districtCode])

  const up = (k, v) => setC(prev => ({ ...prev, [k]: v }))

  const dynValues = useMemo(() => parseJsonSafe(c.listOfCustDynamicFieldValue, {}), [c.listOfCustDynamicFieldValue])
  const setDynVal = (code, val) => {
    const next = { ...dynValues, [code]: val }
    up('listOfCustDynamicFieldValue', JSON.stringify(next))
  }

  const checkDuplicate = async () => {
    setDupInfo(null)
    try {
      const r = await api.checkCustomer({
        id: c.id,
        customerCodeSys: c.customerCodeSys,
        customerMobilePhone: c.customerMobilePhone,
        contactEmail: c.contactEmail,
        mst: c.mst || c.taxCode
      })
      if (r.data?.action === '1') setDupInfo({ warn: true, text: r.data.messages })
      else setDupInfo({ ok: true, text: 'Không phát hiện trùng SĐT di động, Email liên hệ hoặc MST.' })
    } catch (e) { setErr(e.message) }
  }

  const save = async () => {
    setErr('')
    setSaving(true)
    try {
      await api.saveCustomer(c)
      onSaved(isNew ? `Đã tạo mới khách hàng "${c.customerCode}"!` : `Đã cập nhật khách hàng "${c.customerCode}"!`)
    } catch (e) { setErr(e.message) }
    finally { setSaving(false) }
  }

  return (
    <Modal
      title={isNew ? 'Thêm mới Khách hàng' : `Cập nhật Khách hàng: ${c.customerCode} — ${c.customerName}`}
      onClose={onClose}
      xl
      footer={
        <>
          <button type="button" className="btn ghost" onClick={checkDuplicate} style={{ marginRight: 'auto' }}>Kiểm tra trùng (SĐT / Email / MST)</button>
          <button type="button" className="btn gray" onClick={onClose}>Đóng</button>
          <button type="button" className="btn" disabled={saving || loading} onClick={save}>{saving ? 'Đang lưu…' : 'Lưu khách hàng'}</button>
        </>
      }
    >
      {err && <Flash msg={{ ok: false, text: err }} onClose={() => setErr('')} />}
      {dupInfo && <Flash msg={dupInfo} onClose={() => setDupInfo(null)} />}

      {loading ? <p className="muted">Đang tải thông tin khách hàng…</p> : (
        <>
          <div className="tabs">
            <button type="button" className={`tab-btn ${tab === 'main' ? 'active' : ''}`} onClick={() => setTab('main')}>1. Thông tin chính & Vai trò</button>
            <button type="button" className={`tab-btn ${tab === 'address' ? 'active' : ''}`} onClick={() => setTab('address')}>2. Địa chỉ hành chính & Khu vực</button>
            <button type="button" className={`tab-btn ${tab === 'legal_dyn' ? 'active' : ''}`} onClick={() => setTab('legal_dyn')}>3. Pháp lý, Hóa đơn & Trường động ({dynFields.length})</button>
          </div>

          {tab === 'main' && (
            <>
              <div className="form-grid-3">
                <Field label="Mã khách hàng *"><input value={c.customerCode} onChange={e => up('customerCode', e.target.value)} placeholder="VD: KH-TEST-01" /></Field>
                <Field label="Loại khách hàng *">
                  <select value={c.customerType} onChange={e => up('customerType', e.target.value)}>
                    <option value="CANHAN">Cá nhân (CANHAN)</option>
                    <option value="TOCHUC">Tổ chức (TOCHUC)</option>
                  </select>
                </Field>
                <Field label="Giới tính">
                  <select value={c.customerGender} onChange={e => up('customerGender', e.target.value)}>
                    <option value="MALE">Nam</option>
                    <option value="FEMALE">Nữ</option>
                    <option value="OTHER">Khác / Tổ chức</option>
                  </select>
                </Field>
              </div>

              <div className="form-grid-2" style={{ marginTop: 10 }}>
                <Field label="Tên khách hàng *"><input value={c.customerName} onChange={e => up('customerName', e.target.value)} /></Field>
                <Field label="Tên tiếng Anh"><input value={c.customerNameEn || ''} onChange={e => up('customerNameEn', e.target.value)} /></Field>
              </div>

              <div className="form-grid-3" style={{ marginTop: 10 }}>
                <Field label="SĐT di động"><input value={c.customerMobilePhone || ''} onChange={e => up('customerMobilePhone', e.target.value)} placeholder="09xxxxxxxx" /></Field>
                <Field label="SĐT cố định"><input value={c.customerPhoneNo || ''} onChange={e => up('customerPhoneNo', e.target.value)} /></Field>
                <Field label="Email khách hàng"><input value={c.customerEmail || ''} onChange={e => up('customerEmail', e.target.value)} /></Field>
                <Field label="Nhóm khách hàng">
                  <div className="input-group">
                    <input value={c.customerGrpName || c.customerGrpCode || ''} readOnly placeholder="Chọn nhóm KH…" />
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('cgrp')}>Chọn…</button>
                  </div>
                </Field>
                <Field label="Nguồn khách hàng">
                  <div className="input-group">
                    <input value={c.customerSourceName || c.customerSourceCode || ''} readOnly placeholder="Chọn nguồn KH…" />
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('csrc')}>Chọn…</button>
                  </div>
                </Field>
                <Field label="Tài khoản phụ trách (Owner)"><input value={c.userCodeOwner || ''} onChange={e => up('userCodeOwner', e.target.value)} /></Field>
                <Field label="Ảnh đại diện khách hàng">
                  <div className="input-group">
                    <input value={c.customerAvatarPath || ''} onChange={e => up('customerAvatarPath', e.target.value)} placeholder="URL ảnh đại diện khách hàng…" />
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('media_avatar')}>Media…</button>
                  </div>
                </Field>
              </div>

              <div className="section-t">6 Cờ vai trò khách hàng & Trạng thái</div>
              <div className="toolbar">
                {[
                  ['flagDealer', 'Đại lý'],
                  ['flagSupplier', 'Nhà cung cấp'],
                  ['flagShipper', 'Đơn vị giao hàng'],
                  ['flagEndUser', 'Khách hàng cuối'],
                  ['flagBank', 'Ngân hàng'],
                  ['flagInsurrance', 'Bảo hiểm'],
                  ['flagActive', 'Đang hoạt động']
                ].map(([k, lbl]) => (
                  <label key={k} className={`check-chip ${c[k] === '1' ? 'on' : ''}`}>
                    <input type="checkbox" checked={c[k] === '1'} onChange={e => up(k, e.target.checked ? '1' : '0')} /> {lbl}
                  </label>
                ))}
              </div>
              <Field label="Ghi chú (Remark)"><textarea rows={2} value={c.remark || ''} onChange={e => up('remark', e.target.value)} /></Field>
            </>
          )}

          {tab === 'address' && (
            <>
              <div className="form-grid-2">
                <Field label="Địa bàn / Khu vực">
                  <div className="input-group">
                    <input value={c.areaCode ? `${c.areaCode} — ${c.areaName || ''}` : ''} readOnly placeholder="Chọn khu vực…" />
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('area')}>Chọn…</button>
                  </div>
                </Field>
                <Field label="Địa chỉ chi tiết"><input value={c.customerAddress || ''} onChange={e => up('customerAddress', e.target.value)} placeholder="Số nhà, đường…" /></Field>
              </div>

              <div className="form-grid-3" style={{ marginTop: 10 }}>
                <Field label="Tỉnh / Thành phố">
                  <div className="input-group">
                    <select value={c.provinceCode || ''} onChange={e => {
                      const p = provinces.find(x => x.provinceCode === e.target.value)
                      setC(prev => ({ ...prev, provinceCode: e.target.value, provinceName: p?.provinceName || '', districtCode: '', districtName: '', wardCode: '', wardName: '' }))
                    }}>
                      <option value="">— Chọn Tỉnh/TP —</option>
                      {provinces.map(p => <option key={p.provinceCode} value={p.provinceCode}>{p.provinceName}</option>)}
                    </select>
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('province')}>Chọn</button>
                  </div>
                </Field>

                <Field label="Quận / Huyện">
                  <div className="input-group">
                    <select value={c.districtCode || ''} onChange={e => {
                      const d = districts.find(x => x.districtCode === e.target.value)
                      setC(prev => ({ ...prev, districtCode: e.target.value, districtName: d?.districtName || '', wardCode: '', wardName: '' }))
                    }}>
                      <option value="">— Chọn Quận/Huyện —</option>
                      {districts.map(d => <option key={d.districtCode} value={d.districtCode}>{d.districtName}</option>)}
                    </select>
                    <button type="button" className="btn ghost sm" disabled={!c.provinceCode} onClick={() => setPicker('district')}>Chọn</button>
                  </div>
                </Field>

                <Field label="Phường / Xã">
                  <div className="input-group">
                    <select value={c.wardCode || ''} onChange={e => {
                      const w = wards.find(x => x.wardCode === e.target.value)
                      setC(prev => ({ ...prev, wardCode: e.target.value, wardName: w?.wardName || '' }))
                    }}>
                      <option value="">— Chọn Phường/Xã —</option>
                      {wards.map(w => <option key={w.wardCode} value={w.wardCode}>{w.wardName}</option>)}
                    </select>
                    <button type="button" className="btn ghost sm" disabled={!c.districtCode} onClick={() => setPicker('ward')}>Chọn</button>
                  </div>
                </Field>
              </div>

              <div className="form-grid-3" style={{ marginTop: 10 }}>
                <Field label="GLN"><input value={c.gln || ''} onChange={e => up('gln', e.target.value)} /></Field>
                <Field label="Tọa độ GPS (Coordinates)"><input value={c.coordinates || ''} onChange={e => up('coordinates', e.target.value)} placeholder="21.0285,105.8542" /></Field>
                <Field label="Chi nhánh tạo"><input value={c.networkNntFullName || ''} onChange={e => up('networkNntFullName', e.target.value)} /></Field>
              </div>
            </>
          )}

          {tab === 'legal_dyn' && (
            <>
              <div className="form-grid-3">
                <Field label="Loại giấy tờ">
                  <div className="input-group">
                    <input value={c.govIdType ? `${c.govIdType} — ${c.govIdTypeName || ''}` : ''} readOnly />
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('gov')}>Chọn…</button>
                  </div>
                </Field>
                <Field label="Số giấy tờ (CCCD/ĐKKD)"><input value={c.govIdCardNo || ''} onChange={e => up('govIdCardNo', e.target.value)} /></Field>
                <Field label="Mã số thuế (TaxCode / MST)"><input value={c.taxCode || ''} onChange={e => setC(prev => ({ ...prev, taxCode: e.target.value, mst: e.target.value }))} /></Field>
                <Field label="Người đại diện"><input value={c.representName || ''} onChange={e => up('representName', e.target.value)} /></Field>
                <Field label="Chức vụ"><input value={c.representPosition || ''} onChange={e => up('representPosition', e.target.value)} /></Field>
                <Field label="Ngày sinh / Thành lập"><input type="date" value={c.customerDateOfBirth || ''} onChange={e => up('customerDateOfBirth', e.target.value)} /></Field>
                <Field label="Người liên hệ"><input value={c.contactName || ''} onChange={e => up('contactName', e.target.value)} /></Field>
                <Field label="SĐT liên hệ"><input value={c.contactPhone || ''} onChange={e => up('contactPhone', e.target.value)} /></Field>
                <Field label="Email liên hệ"><input value={c.contactEmail || ''} onChange={e => up('contactEmail', e.target.value)} /></Field>
                <Field label="Ngân hàng"><input value={c.bankName || ''} onChange={e => up('bankName', e.target.value)} /></Field>
                <Field label="Số tài khoản"><input value={c.bankAccountNo || ''} onChange={e => up('bankAccountNo', e.target.value)} /></Field>
                <Field label="Facebook"><input value={c.facebook || ''} onChange={e => up('facebook', e.target.value)} /></Field>
              </div>

              <div className="section-t">Thông tin xuất hóa đơn (tự điền từ liên hệ nếu để trống)</div>
              <div className="form-grid-2">
                <Field label="Người mua hàng HĐ"><input value={c.invoiceCustomerName || ''} onChange={e => up('invoiceCustomerName', e.target.value)} /></Field>
                <Field label="Tên đơn vị xuất HĐ"><input value={c.invoiceOrgName || ''} onChange={e => up('invoiceOrgName', e.target.value)} /></Field>
                <Field label="Địa chỉ xuất HĐ"><input value={c.invoiceCustomerAddress || ''} onChange={e => up('invoiceCustomerAddress', e.target.value)} /></Field>
                <Field label="Email nhận HĐ"><input value={c.invoiceEmailSend || ''} onChange={e => up('invoiceEmailSend', e.target.value)} /></Field>
              </div>

              <div className="section-t">Trường động bổ sung</div>
              <div className="form-grid-2">
                {dynFields.map(df => (
                  <Field key={df.code} label={`${df.title} (${df.code})`}>
                    <input
                      value={dynValues[df.code] ?? df.defaultValue ?? ''}
                      onChange={e => setDynVal(df.code, e.target.value)}
                      placeholder={df.defaultValue || ''}
                    />
                  </Field>
                ))}
                {dynFields.length === 0 && <p className="muted">Chưa cấu hình trường động.</p>}
              </div>
            </>
          )}
        </>
      )}

      {picker === 'area' && (
        <PopupPickerModal
          title="Chọn Khu vực / Địa bàn"
          rows={areas}
          rowKey={r => r.areaCode}
          columns={[
            { label: 'Mã khu vực', key: 'areaCode', mono: true },
            { label: 'Cấu trúc cây', key: 'hlevelTitle' },
            { label: 'Tên khu vực', key: 'areaName' }
          ]}
          onPick={a => { setC(prev => ({ ...prev, areaCode: a.areaCode, areaName: a.areaName })); setPicker(null) }}
          onClose={() => setPicker(null)}
        />
      )}

      {picker === 'cgrp' && (
        <PopupPickerModal
          title="Chọn Nhóm khách hàng (Multi-select)"
          rows={custGroups}
          multi
          selectedKeys={(c.customerGrpCode || '').split(',').map(s => s.trim()).filter(Boolean)}
          rowKey={r => r.customerGrpCode}
          columns={[
            { label: 'Mã nhóm', key: 'customerGrpCode', mono: true },
            { label: 'Tên nhóm khách hàng', key: 'customerGrpName' }
          ]}
          onPickMany={chosen => {
            setC(prev => ({
              ...prev,
              customerGrpCode: chosen.map(x => x.customerGrpCode).join(','),
              customerGrpName: chosen.map(x => x.customerGrpName).join(', ')
            }))
            setPicker(null)
          }}
          onClose={() => setPicker(null)}
        />
      )}

      {picker === 'csrc' && (
        <PopupPickerModal
          title="Chọn Nguồn khách hàng"
          rows={custSources}
          rowKey={r => r.customerSourceCode}
          columns={[
            { label: 'Mã nguồn', key: 'customerSourceCode', mono: true },
            { label: 'Tên nguồn khách hàng', key: 'customerSourceName' }
          ]}
          onPick={s => { setC(prev => ({ ...prev, customerSourceCode: s.customerSourceCode, customerSourceName: s.customerSourceName })); setPicker(null) }}
          onClose={() => setPicker(null)}
        />
      )}

      {picker === 'province' && (
        <PopupPickerModal
          title="Chọn Tỉnh / Thành phố"
          rows={provinces}
          rowKey={r => r.provinceCode}
          columns={[{ label: 'Mã', key: 'provinceCode', mono: true }, { label: 'Tên Tỉnh/TP', key: 'provinceName' }]}
          onPick={p => {
            setC(prev => ({ ...prev, provinceCode: p.provinceCode, provinceName: p.provinceName, districtCode: '', districtName: '', wardCode: '', wardName: '' }))
            setPicker(null)
          }}
          onClose={() => setPicker(null)}
        />
      )}

      {picker === 'district' && (
        <PopupPickerModal
          title="Chọn Quận / Huyện"
          rows={districts}
          rowKey={r => r.districtCode}
          columns={[{ label: 'Mã', key: 'districtCode', mono: true }, { label: 'Tên Quận/Huyện', key: 'districtName' }]}
          onPick={d => {
            setC(prev => ({ ...prev, districtCode: d.districtCode, districtName: d.districtName, wardCode: '', wardName: '' }))
            setPicker(null)
          }}
          onClose={() => setPicker(null)}
        />
      )}

      {picker === 'ward' && (
        <PopupPickerModal
          title="Chọn Phường / Xã"
          rows={wards}
          rowKey={r => r.wardCode}
          columns={[{ label: 'Mã', key: 'wardCode', mono: true }, { label: 'Tên Phường/Xã', key: 'wardName' }]}
          onPick={w => { setC(prev => ({ ...prev, wardCode: w.wardCode, wardName: w.wardName })); setPicker(null) }}
          onClose={() => setPicker(null)}
        />
      )}

      {picker === 'gov' && (
        <PopupPickerModal
          title="Chọn Loại giấy tờ"
          rows={govTypes}
          rowKey={r => r.govIdType}
          columns={[{ label: 'Mã', key: 'govIdType', mono: true }, { label: 'Tên loại giấy tờ', key: 'govIdTypeName' }]}
          onPick={g => { setC(prev => ({ ...prev, govIdType: g.govIdType, govIdTypeName: g.govIdTypeName })); setPicker(null) }}
          onClose={() => setPicker(null)}
        />
      )}

      <MediaPickerModal
        open={picker === 'media_avatar'}
        resourceType="Images"
        title="Chọn ảnh đại diện Khách hàng"
        onPick={a => {
          setC(prev => ({ ...prev, customerAvatarName: a.fileName, customerAvatarPath: a.urlPath, flagCustomerAvatarPath: '1' }))
          setPicker(null)
        }}
        onClose={() => setPicker(null)}
      />
    </Modal>
  )
}
