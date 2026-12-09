import React, { useEffect, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api } from '../api'
import { DetailDrawer, Field, Flash, Modal, Pagination, StatusBadge } from '../components/UiKit'
import { useVinaPageExport } from '../vinacore-ui/index.js'

const MASTER_TABS = ['areas', 'cgroups', 'csources', 'provinces', 'districts', 'wards', 'gov', 'dfields', 'geo']

export default function MasterDataPage() {
  const [searchParams, setSearchParams] = useSearchParams()
  const urlTab = searchParams.get('tab')
  const [tab, setTabState] = useState(() => (MASTER_TABS.includes(urlTab) ? urlTab : 'areas'))

  useEffect(() => {
    if (urlTab && MASTER_TABS.includes(urlTab) && urlTab !== tab) {
      setTabState(urlTab)
      setPage(1)
    }
  }, [urlTab])

  const setTab = (next) => {
    setTabState(next)
    setPage(1)
    setQ('')
    setFlagFilter('')
    setSearchParams({ tab: next }, { replace: true })
  }

  const [msg, setMsg] = useState(null)
  const [q, setQ] = useState('')
  const [flagFilter, setFlagFilter] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)

  const [areas, setAreas] = useState([])
  const [cgroups, setCgroups] = useState([])
  const [csources, setCsources] = useState([])
  const [dfields, setDfields] = useState([])
  const [provinces, setProvinces] = useState([])
  const [districts, setDistricts] = useState([])
  const [wards, setWards] = useState([])
  const [govTypes, setGovTypes] = useState([])

  const [geoProv, setGeoProv] = useState('')
  const [geoDist, setGeoDist] = useState('')

  const [modal, setModal] = useState(null)
  const [detailItem, setDetailItem] = useState(null)

  const loadAll = async () => {
    try {
      const [a, cg, cs, df, pr, di, wa, gv] = await Promise.all([
        api.areas(), api.customerGroups(), api.customerSources(), api.dynamicFields(),
        api.provinces(), api.districts({ provinceCode: geoProv }), api.wards({ provinceCode: geoProv, districtCode: geoDist }),
        api.govIdTypes()
      ])
      setAreas(a.data || [])
      setCgroups(cg.data || [])
      setCsources(cs.data || [])
      setDfields(df.data || [])
      setProvinces(pr.data || [])
      setDistricts(di.data || [])
      setWards(wa.data || [])
      setGovTypes(gv.data || [])
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  useEffect(() => { loadAll() }, [geoProv, geoDist])

  const provinceMap = useMemo(() => new Map(provinces.map(p => [p.provinceCode, p.provinceName])), [provinces])
  const districtMap = useMemo(() => new Map(districts.map(d => [d.districtCode, d.districtName])), [districts])

  const kw = q.trim().toLowerCase()
  const filterList = (list, fieldsFn) => list.filter(item => {
    if (flagFilter && item.flagActive !== flagFilter) return false
    if (!kw) return true
    return fieldsFn(item).some(v => String(v || '').toLowerCase().includes(kw))
  })

  const filteredAreas = useMemo(() => filterList(areas, a => [a.areaCode, a.areaName, a.areaDesc, a.areaCodeParent]), [areas, kw, flagFilter])
  const filteredCgroups = useMemo(() => filterList(cgroups, g => [g.customerGrpCode, g.customerGrpName, g.customerGrpDesc]), [cgroups, kw, flagFilter])
  const filteredCsources = useMemo(() => filterList(csources, s => [s.customerSourceCode, s.customerSourceName, s.customerSourceDesc]), [csources, kw, flagFilter])
  const filteredProvinces = useMemo(() => filterList(provinces, p => [p.provinceCode, p.provinceName]), [provinces, kw, flagFilter])
  const filteredDistricts = useMemo(() => filterList(districts, d => [d.districtCode, d.districtName, d.provinceCode]), [districts, kw, flagFilter])
  const filteredWards = useMemo(() => filterList(wards, w => [w.wardCode, w.wardName, w.districtCode, w.provinceCode]), [wards, kw, flagFilter])
  const filteredGov = useMemo(() => filterList(govTypes, g => [g.govIdType, g.govIdTypeName, g.remark]), [govTypes, kw, flagFilter])
  const filteredDfields = useMemo(() => filterList(dfields, f => [f.code, f.title, f.defaultValue]), [dfields, kw, flagFilter])

  const slicePage = (list) => list.slice((page - 1) * pageSize, page * pageSize)

  const exportMaster = async (format, spec) => {
    try {
      if (format === 'xlsx') await api.exportTableExcel(spec)
      else await api.exportTablePdf(spec)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const getCurrentExportSpec = () => {
    switch (tab) {
      case 'areas':
        return {
          title: 'DANH MỤC KHU VỰC / ĐỊA BÀN (Mst_Area)',
          subtitle: `Tổng số: ${filteredAreas.length} bản ghi`,
          fileName: 'MiniPIM-Mst_Area',
          headers: ['Mã khu vực', 'Tên khu vực', 'Cấu trúc cây', 'Cấp', 'Khu vực cha', 'Mô tả', 'Trạng thái'],
          rows: filteredAreas.map(a => [a.areaCode, a.areaName, a.hlevelTitle, a.areaLevel, a.areaCodeParent || 'Cấp gốc', a.areaDesc || '', a.flagActive === '1' ? 'Hoạt động' : 'Ngừng'])
        }
      case 'cgroups':
        return {
          title: 'DANH MỤC NHÓM KHÁCH HÀNG (Mst_CustomerGroup)',
          subtitle: `Tổng số: ${filteredCgroups.length} bản ghi`,
          fileName: 'MiniPIM-Mst_CustomerGroup',
          headers: ['Mã nhóm KH', 'Tên nhóm KH', 'Cấp', 'Mô tả', 'Trạng thái'],
          rows: filteredCgroups.map(g => [g.customerGrpCode, g.customerGrpName, g.customerGrpLevel, g.customerGrpDesc || '', g.flagActive === '1' ? 'Hoạt động' : 'Ngừng'])
        }
      case 'csources':
        return {
          title: 'DANH MỤC NGUỒN KHÁCH HÀNG (Mst_CustomerSource)',
          subtitle: `Tổng số: ${filteredCsources.length} bản ghi`,
          fileName: 'MiniPIM-Mst_CustomerSource',
          headers: ['Mã nguồn KH', 'Tên nguồn KH', 'Cấp', 'Mô tả', 'Trạng thái'],
          rows: filteredCsources.map(s => [s.customerSourceCode, s.customerSourceName, s.customerSourceLevel, s.customerSourceDesc || '', s.flagActive === '1' ? 'Hoạt động' : 'Ngừng'])
        }
      case 'provinces':
        return {
          title: 'DANH MỤC TỈNH / THÀNH PHỐ (Mst_Province)',
          subtitle: `Tổng số: ${filteredProvinces.length} bản ghi`,
          fileName: 'MiniPIM-Mst_Province',
          headers: ['Mã Tỉnh/TP', 'Tên Tỉnh/Thành phố', 'Số Quận/Huyện', 'Trạng thái'],
          rows: filteredProvinces.map(p => [p.provinceCode, p.provinceName, p.districtCount ?? 0, p.flagActive === '1' ? 'Hoạt động' : 'Ngừng'])
        }
      case 'districts':
        return {
          title: 'DANH MỤC QUẬN / HUYỆN (Mst_District)',
          subtitle: `Tổng số: ${filteredDistricts.length} bản ghi`,
          fileName: 'MiniPIM-Mst_District',
          headers: ['Mã Quận/Huyện', 'Mã Tỉnh/TP', 'Tên Tỉnh/TP', 'Tên Quận/Huyện', 'Trạng thái'],
          rows: filteredDistricts.map(d => [d.districtCode, d.provinceCode, provinceMap.get(d.provinceCode) || d.provinceCode, d.districtName, d.flagActive === '1' ? 'Hoạt động' : 'Ngừng'])
        }
      case 'wards':
        return {
          title: 'DANH MỤC PHƯỜNG / XÃ (Mst_Ward)',
          subtitle: `Tổng số: ${filteredWards.length} bản ghi`,
          fileName: 'MiniPIM-Mst_Ward',
          headers: ['Mã Phường/Xã', 'Mã Tỉnh/TP', 'Mã Quận/Huyện', 'Tên Phường/Xã', 'Trạng thái'],
          rows: filteredWards.map(w => [w.wardCode, w.provinceCode, w.districtCode, w.wardName, w.flagActive === '1' ? 'Hoạt động' : 'Ngừng'])
        }
      case 'gov':
        return {
          title: 'DANH MỤC LOẠI GIẤY TỜ (Mst_GovIDType)',
          subtitle: `Tổng số: ${filteredGov.length} bản ghi`,
          fileName: 'MiniPIM-Mst_GovIDType',
          headers: ['Mã loại giấy tờ', 'Tên loại giấy tờ', 'Ghi chú', 'Số KH dùng', 'Trạng thái'],
          rows: filteredGov.map(g => [g.govIdType, g.govIdTypeName, g.remark || '', g.customerCount ?? 0, g.flagActive === '1' ? 'Hoạt động' : 'Ngừng'])
        }
      case 'geo':
        return {
          title: 'CÂY ĐỊA GIỚI HÀNH CHÍNH TỔNG HỢP (Tỉnh / Quận / Phường)',
          subtitle: `${filteredProvinces.length} Tỉnh/TP · ${filteredDistricts.length} Quận/Huyện · ${filteredWards.length} Phường/Xã`,
          fileName: 'MiniPIM-Geo-Hierarchy',
          headers: ['Cấp hành chính', 'Mã', 'Tên đơn vị', 'Thuộc cấp trên', 'Trạng thái'],
          rows: [
            ...filteredProvinces.map(p => ['Tỉnh / TP', p.provinceCode, p.provinceName, 'Việt Nam', p.flagActive === '1' ? 'Hoạt động' : 'Ngừng']),
            ...filteredDistricts.map(d => ['Quận / Huyện', d.districtCode, d.districtName, provinceMap.get(d.provinceCode) || d.provinceCode, d.flagActive === '1' ? 'Hoạt động' : 'Ngừng']),
            ...filteredWards.map(w => ['Phường / Xã', w.wardCode, w.wardName, districtMap.get(w.districtCode) || w.districtCode, w.flagActive === '1' ? 'Hoạt động' : 'Ngừng'])
          ]
        }
      default:
        return {
          title: 'TRƯỜNG ĐỘNG KHÁCH HÀNG (Customer_DynamicField)',
          subtitle: `Tổng số: ${filteredDfields.length} bản ghi`,
          fileName: 'MiniPIM-Customer_DynamicField',
          headers: ['Mã trường', 'Tiêu đề', 'Kiểu dữ liệu', 'Control', 'Giá trị mặc định', 'Trạng thái'],
          rows: filteredDfields.map(f => [f.code, f.title, f.dataTypeName, f.controlTypeName, f.defaultValue || '', f.flagActive === '1' ? 'Hoạt động' : 'Ngừng'])
        }
    }
  }

  useVinaPageExport({
    title: getCurrentExportSpec().title,
    onExportExcel: () => api.exportTableExcel(getCurrentExportSpec()),
    onExportPdf: () => api.exportTablePdf(getCurrentExportSpec())
  }, [tab, filteredAreas, filteredCgroups, filteredCsources, filteredProvinces, filteredDistricts, filteredWards, filteredGov, filteredDfields, provinceMap, districtMap])

  const submitModal = async () => {
    if (!modal) return
    const { kind, isNew, data } = modal
    try {
      if (kind === 'area') {
        if (isNew) await api.createArea(data); else await api.updateArea(data.areaCode, data)
      } else if (kind === 'cgroup') {
        if (isNew) await api.createCustomerGroup(data); else await api.updateCustomerGroup(data.customerGrpCode, data)
      } else if (kind === 'csource') {
        if (isNew) await api.createCustomerSource(data); else await api.updateCustomerSource(data.customerSourceCode, data)
      } else if (kind === 'dfield') {
        if (isNew) await api.createDynamicField(data); else await api.updateDynamicField(data.code, data)
      } else if (kind === 'province') {
        if (isNew) await api.createProvince(data); else await api.updateProvince(data.provinceCode, data)
      } else if (kind === 'district') {
        if (isNew) await api.createDistrict(data); else await api.updateDistrict(data.districtCode, data)
      } else if (kind === 'ward') {
        if (isNew) await api.createWard(data); else await api.updateWard(data.wardCode, data)
      } else if (kind === 'gov') {
        if (isNew) await api.createGovIdType(data); else await api.updateGovIdType(data.govIdType, data)
      }
      setMsg({ ok: true, text: isNew ? 'Tạo mới thành công!' : 'Cập nhật thành công!' })
      setModal(null)
      loadAll()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const removeItem = async (kind, code) => {
    try {
      if (kind === 'area') await api.deleteArea(code)
      else if (kind === 'cgroup') await api.deleteCustomerGroup(code)
      else if (kind === 'csource') await api.deleteCustomerSource(code)
      else if (kind === 'dfield') await api.deleteDynamicField(code)
      else if (kind === 'province') await api.deleteProvince(code)
      else if (kind === 'district') await api.deleteDistrict(code)
      else if (kind === 'ward') await api.deleteWard(code)
      else if (kind === 'gov') await api.deleteGovIdType(code)
      setMsg({ ok: true, text: `Đã xóa "${code}"!` })
      loadAll()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const renderFilterBar = (addLabel, onAdd, extraFilters = null) => (
    <div className="card">
      <div className="toolbar" style={{ marginBottom: 0 }}>
        <div style={{ minWidth: 240, flex: 1 }}>
          <input
            value={q}
            onChange={e => { setQ(e.target.value); setPage(1) }}
            placeholder="Tìm theo mã, tên, mô tả…"
          />
        </div>
        {extraFilters}
        <select style={{ width: 170 }} value={flagFilter} onChange={e => { setFlagFilter(e.target.value); setPage(1) }}>
          <option value="">— Tất cả trạng thái —</option>
          <option value="1">Đang hoạt động</option>
          <option value="0">Ngừng hoạt động</option>
        </select>
        <button className="btn sm" onClick={onAdd}>{addLabel}</button>
      </div>
    </div>
  )

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Danh mục Master &amp; Địa giới hành chính</h1>
          <div className="muted" style={{ fontSize: 12 }}>Quản lý Khu vực (Mst_Area), Nhóm KH, Nguồn KH, Tỉnh/Thành, Quận/Huyện, Phường/Xã, Loại giấy tờ &amp; Trường động</div>
        </div>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="tabs">
        <button className={`tab-btn ${tab === 'areas' ? 'active' : ''}`} onClick={() => setTab('areas')}>Khu vực ({areas.length})</button>
        <button className={`tab-btn ${tab === 'cgroups' ? 'active' : ''}`} onClick={() => setTab('cgroups')}>Nhóm KH ({cgroups.length})</button>
        <button className={`tab-btn ${tab === 'csources' ? 'active' : ''}`} onClick={() => setTab('csources')}>Nguồn KH ({csources.length})</button>
        <button className={`tab-btn ${tab === 'provinces' ? 'active' : ''}`} onClick={() => setTab('provinces')}>Tỉnh/Thành ({provinces.length})</button>
        <button className={`tab-btn ${tab === 'districts' ? 'active' : ''}`} onClick={() => setTab('districts')}>Quận/Huyện ({districts.length})</button>
        <button className={`tab-btn ${tab === 'wards' ? 'active' : ''}`} onClick={() => setTab('wards')}>Phường/Xã ({wards.length})</button>
        <button className={`tab-btn ${tab === 'gov' ? 'active' : ''}`} onClick={() => setTab('gov')}>Loại giấy tờ ({govTypes.length})</button>
        <button className={`tab-btn ${tab === 'dfields' ? 'active' : ''}`} onClick={() => setTab('dfields')}>Trường động KH ({dfields.length})</button>
        <button className={`tab-btn ${tab === 'geo' ? 'active' : ''}`} onClick={() => setTab('geo')}>Cây Geo tổng hợp</button>
      </div>

      {tab === 'areas' && (
        <>
          {renderFilterBar('+ Thêm khu vực', () => setModal({ kind: 'area', isNew: true, data: { areaCode: '', areaName: '', areaCodeParent: '', areaDesc: '', flagActive: '1' } }))}
          <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã khu vực</th><th>Cấu trúc cây</th><th>Cấp</th><th>Khu vực cha</th><th>Mô tả</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {slicePage(filteredAreas).map(a => (
                    <tr key={a.areaCode} className="tr-click" onClick={() => setDetailItem({
                      kind: 'area', code: a.areaCode, title: `${a.areaCode} — ${a.areaName}`, subtitle: 'Chi tiết khu vực / địa bàn (Mst_Area)', active: a.flagActive === '1', data: a,
                      fields: [['Mã khu vực', a.areaCode], ['Tên khu vực', a.areaName], ['Cấp độ', `Cấp ${a.areaLevel}`], ['Khu vực cha', a.areaCodeParent || 'Cấp gốc'], ['Mô tả', a.areaDesc || '—']]
                    })}>
                      <td className="mono">{a.areaCode}</td>
                      <td style={{ fontWeight: a.areaLevel === 1 ? 700 : 400 }}>{a.hlevelTitle}</td>
                      <td><span className="pill">Cấp {a.areaLevel}</span></td>
                      <td className="mono">{a.areaCodeParent || '—'}</td>
                      <td>{a.areaDesc || '—'}</td>
                      <td><StatusBadge active={a.flagActive === '1'} /></td>
                      <td className="right" onClick={e => e.stopPropagation()}>
                        <button className="btn ghost sm" onClick={() => setModal({ kind: 'area', isNew: false, data: { ...a } })}>Sửa</button>{' '}
                        <button className="btn gray sm" onClick={() => removeItem('area', a.areaCode)}>Xóa</button>
                      </td>
                    </tr>
                  ))}
                  {filteredAreas.length === 0 && <tr><td colSpan={7} className="muted center" style={{ padding: 20 }}>Không có khu vực khớp bộ lọc.</td></tr>}
                </tbody>
              </table>
            </div>
            <Pagination total={filteredAreas.length} page={page} pageSize={pageSize} onPageChange={setPage} onPageSizeChange={s => { setPageSize(s); setPage(1) }} />
          </div>
        </>
      )}

      {tab === 'cgroups' && (
        <>
          {renderFilterBar('+ Thêm nhóm KH', () => setModal({ kind: 'cgroup', isNew: true, data: { customerGrpCode: '', customerGrpName: '', customerGrpDesc: '', flagActive: '1' } }))}
          <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã nhóm</th><th>Tên nhóm khách hàng</th><th>Cấp</th><th>Mô tả</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {slicePage(filteredCgroups).map(g => (
                    <tr key={g.customerGrpCode} className="tr-click" onClick={() => setDetailItem({
                      kind: 'cgroup', code: g.customerGrpCode, title: `${g.customerGrpCode} — ${g.customerGrpName}`, subtitle: 'Chi tiết nhóm khách hàng (Mst_CustomerGroup)', active: g.flagActive === '1', data: g,
                      fields: [['Mã nhóm KH', g.customerGrpCode], ['Tên nhóm KH', g.customerGrpName], ['Cấp nhóm', `Cấp ${g.customerGrpLevel}`], ['Mô tả', g.customerGrpDesc || '—']]
                    })}>
                      <td className="mono">{g.customerGrpCode}</td>
                      <td style={{ fontWeight: 600 }}>{g.customerGrpName}</td>
                      <td><span className="pill">Cấp {g.customerGrpLevel}</span></td>
                      <td>{g.customerGrpDesc || '—'}</td>
                      <td><StatusBadge active={g.flagActive === '1'} /></td>
                      <td className="right" onClick={e => e.stopPropagation()}>
                        <button className="btn ghost sm" onClick={() => setModal({ kind: 'cgroup', isNew: false, data: { ...g } })}>Sửa</button>{' '}
                        <button className="btn gray sm" onClick={() => removeItem('cgroup', g.customerGrpCode)}>Xóa</button>
                      </td>
                    </tr>
                  ))}
                  {filteredCgroups.length === 0 && <tr><td colSpan={6} className="muted center" style={{ padding: 20 }}>Không có nhóm khách hàng khớp bộ lọc.</td></tr>}
                </tbody>
              </table>
            </div>
            <Pagination total={filteredCgroups.length} page={page} pageSize={pageSize} onPageChange={setPage} onPageSizeChange={s => { setPageSize(s); setPage(1) }} />
          </div>
        </>
      )}

      {tab === 'csources' && (
        <>
          {renderFilterBar('+ Thêm nguồn KH', () => setModal({ kind: 'csource', isNew: true, data: { customerSourceCode: '', customerSourceName: '', customerSourceDesc: '', flagActive: '1' } }))}
          <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã nguồn</th><th>Tên nguồn khách hàng</th><th>Cấp</th><th>Mô tả</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {slicePage(filteredCsources).map(s => (
                    <tr key={s.customerSourceCode} className="tr-click" onClick={() => setDetailItem({
                      kind: 'csource', code: s.customerSourceCode, title: `${s.customerSourceCode} — ${s.customerSourceName}`, subtitle: 'Chi tiết nguồn khách hàng (Mst_CustomerSource)', active: s.flagActive === '1', data: s,
                      fields: [['Mã nguồn KH', s.customerSourceCode], ['Tên nguồn KH', s.customerSourceName], ['Cấp nguồn', `Cấp ${s.customerSourceLevel}`], ['Mô tả', s.customerSourceDesc || '—']]
                    })}>
                      <td className="mono">{s.customerSourceCode}</td>
                      <td style={{ fontWeight: 600 }}>{s.customerSourceName}</td>
                      <td><span className="pill">Cấp {s.customerSourceLevel}</span></td>
                      <td>{s.customerSourceDesc || '—'}</td>
                      <td><StatusBadge active={s.flagActive === '1'} /></td>
                      <td className="right" onClick={e => e.stopPropagation()}>
                        <button className="btn ghost sm" onClick={() => setModal({ kind: 'csource', isNew: false, data: { ...s } })}>Sửa</button>{' '}
                        <button className="btn gray sm" onClick={() => removeItem('csource', s.customerSourceCode)}>Xóa</button>
                      </td>
                    </tr>
                  ))}
                  {filteredCsources.length === 0 && <tr><td colSpan={6} className="muted center" style={{ padding: 20 }}>Không có nguồn khách hàng khớp bộ lọc.</td></tr>}
                </tbody>
              </table>
            </div>
            <Pagination total={filteredCsources.length} page={page} pageSize={pageSize} onPageChange={setPage} onPageSizeChange={s => { setPageSize(s); setPage(1) }} />
          </div>
        </>
      )}

      {tab === 'provinces' && (
        <>
          {renderFilterBar('+ Thêm Tỉnh/Thành', () => setModal({ kind: 'province', isNew: true, data: { provinceCode: '', provinceName: '', flagActive: '1' } }))}
          <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã Tỉnh/TP</th><th>Tên Tỉnh / Thành phố</th><th>Số Quận/Huyện</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {slicePage(filteredProvinces).map(p => (
                    <tr key={p.provinceCode} className="tr-click" onClick={() => setDetailItem({
                      kind: 'province', code: p.provinceCode, title: `${p.provinceCode} — ${p.provinceName}`, subtitle: 'Danh mục Tỉnh/Thành phố (Mst_Province)', active: p.flagActive === '1', data: p,
                      fields: [['Mã Tỉnh/TP', p.provinceCode], ['Tên Tỉnh/TP', p.provinceName], ['Số Quận/Huyện', String(p.districtCount ?? 0)]]
                    })}>
                      <td className="mono">{p.provinceCode}</td>
                      <td style={{ fontWeight: 600 }}>{p.provinceName}</td>
                      <td><span className="pill">{p.districtCount ?? 0}</span></td>
                      <td><StatusBadge active={p.flagActive === '1'} /></td>
                      <td className="right" onClick={e => e.stopPropagation()}>
                        <button className="btn ghost sm" onClick={() => setModal({ kind: 'province', isNew: false, data: { ...p } })}>Sửa</button>{' '}
                        <button className="btn gray sm" onClick={() => removeItem('province', p.provinceCode)}>Xóa</button>
                      </td>
                    </tr>
                  ))}
                  {filteredProvinces.length === 0 && <tr><td colSpan={5} className="muted center" style={{ padding: 20 }}>Không có Tỉnh/Thành phố khớp bộ lọc.</td></tr>}
                </tbody>
              </table>
            </div>
            <Pagination total={filteredProvinces.length} page={page} pageSize={pageSize} onPageChange={setPage} onPageSizeChange={s => { setPageSize(s); setPage(1) }} />
          </div>
        </>
      )}

      {tab === 'districts' && (
        <>
          {renderFilterBar(
            '+ Thêm Quận/Huyện',
            () => setModal({ kind: 'district', isNew: true, data: { districtCode: '', provinceCode: geoProv || provinces[0]?.provinceCode || '', districtName: '', flagActive: '1' } }),
            <select style={{ width: 200 }} value={geoProv} onChange={e => { setGeoProv(e.target.value); setGeoDist(''); setPage(1) }}>
              <option value="">— Tất cả Tỉnh/TP —</option>
              {provinces.map(p => <option key={p.provinceCode} value={p.provinceCode}>{p.provinceCode} — {p.provinceName}</option>)}
            </select>
          )}
          <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã Quận/Huyện</th><th>Mã Tỉnh/TP</th><th>Tên Tỉnh/TP</th><th>Tên Quận / Huyện</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {slicePage(filteredDistricts).map(d => (
                    <tr key={d.districtCode} className="tr-click" onClick={() => setDetailItem({
                      kind: 'district', code: d.districtCode, title: `${d.districtCode} — ${d.districtName}`, subtitle: 'Danh mục Quận/Huyện (Mst_District)', active: d.flagActive === '1', data: d,
                      fields: [['Mã Quận/Huyện', d.districtCode], ['Tên Quận/Huyện', d.districtName], ['Thuộc Tỉnh/TP', `${d.provinceCode} (${provinceMap.get(d.provinceCode) || ''})`]]
                    })}>
                      <td className="mono">{d.districtCode}</td>
                      <td className="mono">{d.provinceCode}</td>
                      <td>{provinceMap.get(d.provinceCode) || d.provinceCode}</td>
                      <td style={{ fontWeight: 600 }}>{d.districtName}</td>
                      <td><StatusBadge active={d.flagActive === '1'} /></td>
                      <td className="right" onClick={e => e.stopPropagation()}>
                        <button className="btn ghost sm" onClick={() => setModal({ kind: 'district', isNew: false, data: { ...d } })}>Sửa</button>{' '}
                        <button className="btn gray sm" onClick={() => removeItem('district', d.districtCode)}>Xóa</button>
                      </td>
                    </tr>
                  ))}
                  {filteredDistricts.length === 0 && <tr><td colSpan={6} className="muted center" style={{ padding: 20 }}>Không có Quận/Huyện khớp bộ lọc.</td></tr>}
                </tbody>
              </table>
            </div>
            <Pagination total={filteredDistricts.length} page={page} pageSize={pageSize} onPageChange={setPage} onPageSizeChange={s => { setPageSize(s); setPage(1) }} />
          </div>
        </>
      )}

      {tab === 'wards' && (
        <>
          {renderFilterBar(
            '+ Thêm Phường/Xã',
            () => setModal({ kind: 'ward', isNew: true, data: { wardCode: '', provinceCode: geoProv || provinces[0]?.provinceCode || '', districtCode: geoDist || districts[0]?.districtCode || '', wardName: '', flagActive: '1' } }),
            <>
              <select style={{ width: 180 }} value={geoProv} onChange={e => { setGeoProv(e.target.value); setGeoDist(''); setPage(1) }}>
                <option value="">— Tất cả Tỉnh/TP —</option>
                {provinces.map(p => <option key={p.provinceCode} value={p.provinceCode}>{p.provinceName}</option>)}
              </select>
              <select style={{ width: 180 }} value={geoDist} onChange={e => { setGeoDist(e.target.value); setPage(1) }}>
                <option value="">— Tất cả Quận/Huyện —</option>
                {districts.map(d => <option key={d.districtCode} value={d.districtCode}>{d.districtName}</option>)}
              </select>
            </>
          )}
          <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã Phường/Xã</th><th>Tỉnh/TP</th><th>Quận/Huyện</th><th>Tên Phường / Xã</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {slicePage(filteredWards).map(w => (
                    <tr key={w.wardCode} className="tr-click" onClick={() => setDetailItem({
                      kind: 'ward', code: w.wardCode, title: `${w.wardCode} — ${w.wardName}`, subtitle: 'Danh mục Phường/Xã (Mst_Ward)', active: w.flagActive === '1', data: w,
                      fields: [['Mã Phường/Xã', w.wardCode], ['Tên Phường/Xã', w.wardName], ['Quận/Huyện', `${w.districtCode} (${districtMap.get(w.districtCode) || ''})`], ['Tỉnh/TP', `${w.provinceCode} (${provinceMap.get(w.provinceCode) || ''})`]]
                    })}>
                      <td className="mono">{w.wardCode}</td>
                      <td>{provinceMap.get(w.provinceCode) || w.provinceCode}</td>
                      <td>{districtMap.get(w.districtCode) || w.districtCode}</td>
                      <td style={{ fontWeight: 600 }}>{w.wardName}</td>
                      <td><StatusBadge active={w.flagActive === '1'} /></td>
                      <td className="right" onClick={e => e.stopPropagation()}>
                        <button className="btn ghost sm" onClick={() => setModal({ kind: 'ward', isNew: false, data: { ...w } })}>Sửa</button>{' '}
                        <button className="btn gray sm" onClick={() => removeItem('ward', w.wardCode)}>Xóa</button>
                      </td>
                    </tr>
                  ))}
                  {filteredWards.length === 0 && <tr><td colSpan={6} className="muted center" style={{ padding: 20 }}>Không có Phường/Xã khớp bộ lọc.</td></tr>}
                </tbody>
              </table>
            </div>
            <Pagination total={filteredWards.length} page={page} pageSize={pageSize} onPageChange={setPage} onPageSizeChange={s => { setPageSize(s); setPage(1) }} />
          </div>
        </>
      )}

      {tab === 'gov' && (
        <>
          {renderFilterBar('+ Thêm loại giấy tờ', () => setModal({ kind: 'gov', isNew: true, data: { govIdType: '', govIdTypeName: '', remark: '', flagActive: '1' } }))}
          <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã loại giấy tờ</th><th>Tên loại giấy tờ</th><th>Ghi chú</th><th>KH sử dụng</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {slicePage(filteredGov).map(g => (
                    <tr key={g.govIdType} className="tr-click" onClick={() => setDetailItem({
                      kind: 'gov', code: g.govIdType, title: `${g.govIdType} — ${g.govIdTypeName}`, subtitle: 'Loại giấy tờ pháp lý khách hàng (Mst_GovIDType)', active: g.flagActive === '1', data: g,
                      fields: [['Mã loại giấy tờ', g.govIdType], ['Tên loại giấy tờ', g.govIdTypeName], ['Số KH sử dụng', String(g.customerCount ?? 0)], ['Ghi chú', g.remark || '—']]
                    })}>
                      <td className="mono">{g.govIdType}</td>
                      <td style={{ fontWeight: 600 }}>{g.govIdTypeName}</td>
                      <td>{g.remark || '—'}</td>
                      <td><span className="pill">{g.customerCount}</span></td>
                      <td><StatusBadge active={g.flagActive === '1'} /></td>
                      <td className="right" onClick={e => e.stopPropagation()}>
                        <button className="btn ghost sm" onClick={() => setModal({ kind: 'gov', isNew: false, data: { ...g } })}>Sửa</button>{' '}
                        <button className="btn gray sm" onClick={() => removeItem('gov', g.govIdType)}>Xóa</button>
                      </td>
                    </tr>
                  ))}
                  {filteredGov.length === 0 && <tr><td colSpan={6} className="muted center" style={{ padding: 20 }}>Không có loại giấy tờ khớp bộ lọc.</td></tr>}
                </tbody>
              </table>
            </div>
            <Pagination total={filteredGov.length} page={page} pageSize={pageSize} onPageChange={setPage} onPageSizeChange={s => { setPageSize(s); setPage(1) }} />
          </div>
        </>
      )}

      {tab === 'dfields' && (
        <>
          {renderFilterBar('+ Thêm trường động', () => setModal({ kind: 'dfield', isNew: true, data: { code: '', title: '', dataType: 1, controlType: 1, defaultValue: '', flagActive: '1' } }))}
          <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã</th><th>Tiêu đề</th><th>Kiểu dữ liệu</th><th>Control</th><th>Mặc định</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {slicePage(filteredDfields).map(f => (
                    <tr key={f.code} className="tr-click" onClick={() => setDetailItem({
                      kind: 'dfield', code: f.code, title: `${f.code} — ${f.title}`, subtitle: 'Cấu hình trường dữ liệu bổ sung', active: f.flagActive === '1', data: f,
                      fields: [['Mã trường', f.code], ['Tiêu đề hiển thị', f.title], ['Kiểu dữ liệu', f.dataTypeName], ['Loại điều khiển', f.controlTypeName], ['Giá trị mặc định', f.defaultValue || '—']]
                    })}>
                      <td className="mono">{f.code}</td>
                      <td style={{ fontWeight: 600 }}>{f.title}</td>
                      <td><span className="pill">{f.dataTypeName}</span></td>
                      <td>{f.controlTypeName}</td>
                      <td>{f.defaultValue || '—'}</td>
                      <td><StatusBadge active={f.flagActive === '1'} /></td>
                      <td className="right" onClick={e => e.stopPropagation()}>
                        <button className="btn ghost sm" onClick={() => setModal({ kind: 'dfield', isNew: false, data: { ...f } })}>Sửa</button>{' '}
                        <button className="btn gray sm" onClick={() => removeItem('dfield', f.code)}>Xóa</button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <Pagination total={filteredDfields.length} page={page} pageSize={pageSize} onPageChange={setPage} onPageSizeChange={s => { setPageSize(s); setPage(1) }} />
          </div>
        </>
      )}

      {tab === 'geo' && (
        <>
          <div className="card">
            <div className="row">
              <Field label="Lọc theo Tỉnh / Thành phố">
                <select value={geoProv} onChange={e => { setGeoProv(e.target.value); setGeoDist('') }}>
                  <option value="">— Tất cả Tỉnh/TP —</option>
                  {provinces.map(p => <option key={p.provinceCode} value={p.provinceCode}>{p.provinceCode} — {p.provinceName}</option>)}
                </select>
              </Field>
              <Field label="Lọc theo Quận / Huyện">
                <select value={geoDist} onChange={e => setGeoDist(e.target.value)}>
                  <option value="">— Tất cả Quận/Huyện —</option>
                  {districts.map(d => <option key={d.districtCode} value={d.districtCode}>{d.districtCode} — {d.districtName}</option>)}
                </select>
              </Field>
            </div>
          </div>

          <div className="grid" style={{ gridTemplateColumns: 'repeat(auto-fit, minmax(340px, 1fr))' }}>
            <div className="card">
              <div className="toolbar">
                <h3 style={{ margin: 0 }}>Tỉnh / TP ({provinces.length})</h3>
                <div className="sp" />
                <button className="btn sm" onClick={() => setModal({ kind: 'province', isNew: true, data: { provinceCode: '', provinceName: '', flagActive: '1' } })}>+ Thêm</button>
              </div>
              <div className="table-wrap">
              <table>
                <thead><tr><th>Mã</th><th>Tên Tỉnh/TP</th><th>Quận</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {provinces.map(p => (
                    <tr key={p.provinceCode}>
                      <td className="mono">{p.provinceCode}</td>
                      <td>{p.provinceName}</td>
                      <td><span className="pill">{p.districtCount}</span></td>
                      <td className="right">
                        <button className="btn ghost sm" onClick={() => setModal({ kind: 'province', isNew: false, data: { ...p } })}>Sửa</button>{' '}
                        <button className="btn gray sm" onClick={() => removeItem('province', p.provinceCode)}>Xóa</button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
              </div>
            </div>

            <div className="card">
              <div className="toolbar">
                <h3 style={{ margin: 0 }}>Quận / Huyện ({districts.length})</h3>
                <div className="sp" />
                <button className="btn sm" onClick={() => setModal({ kind: 'district', isNew: true, data: { districtCode: '', provinceCode: geoProv || provinces[0]?.provinceCode || '', districtName: '', flagActive: '1' } })}>+ Thêm</button>
              </div>
              <div className="table-wrap">
              <table>
                <thead><tr><th>Mã</th><th>Tỉnh</th><th>Tên Quận/Huyện</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {districts.map(d => (
                    <tr key={d.districtCode}>
                      <td className="mono">{d.districtCode}</td>
                      <td className="mono">{d.provinceCode}</td>
                      <td>{d.districtName}</td>
                      <td className="right">
                        <button className="btn ghost sm" onClick={() => setModal({ kind: 'district', isNew: false, data: { ...d } })}>Sửa</button>{' '}
                        <button className="btn gray sm" onClick={() => removeItem('district', d.districtCode)}>Xóa</button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
              </div>
            </div>

            <div className="card">
              <div className="toolbar">
                <h3 style={{ margin: 0 }}>Phường / Xã ({wards.length})</h3>
                <div className="sp" />
                <button className="btn sm" onClick={() => setModal({ kind: 'ward', isNew: true, data: { wardCode: '', provinceCode: geoProv || provinces[0]?.provinceCode || '', districtCode: geoDist || districts[0]?.districtCode || '', wardName: '', flagActive: '1' } })}>+ Thêm</button>
              </div>
              <div className="table-wrap">
              <table>
                <thead><tr><th>Mã</th><th>Quận</th><th>Tên Phường/Xã</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {wards.map(w => (
                    <tr key={w.wardCode}>
                      <td className="mono">{w.wardCode}</td>
                      <td className="mono">{w.districtCode}</td>
                      <td>{w.wardName}</td>
                      <td className="right">
                        <button className="btn ghost sm" onClick={() => setModal({ kind: 'ward', isNew: false, data: { ...w } })}>Sửa</button>{' '}
                        <button className="btn gray sm" onClick={() => removeItem('ward', w.wardCode)}>Xóa</button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
              </div>
            </div>
          </div>
        </>
      )}

      <DetailDrawer
        open={!!detailItem}
        title={detailItem?.title || ''}
        subtitle={detailItem?.subtitle || ''}
        badges={detailItem && <StatusBadge active={detailItem.active} />}
        onClose={() => setDetailItem(null)}
        footer={detailItem && (
          <>
            <button className="btn gray" onClick={() => setDetailItem(null)}>Đóng</button>
            <button className="btn danger" onClick={() => { const cur = detailItem; setDetailItem(null); removeItem(cur.kind, cur.code) }}>Xóa</button>
            <button className="btn" onClick={() => { const cur = detailItem; setDetailItem(null); setModal({ kind: cur.kind, isNew: false, data: { ...cur.data } }) }}>Chỉnh sửa</button>
          </>
        )}
      >
        {detailItem && (
          <div className="dl">
            {detailItem.fields.map(([k, v], idx) => (
              <div className="dl-item" key={idx}>
                <span className="k">{k}</span>
                <span className="v">{v}</span>
              </div>
            ))}
          </div>
        )}
      </DetailDrawer>

      {modal && (
        <Modal
          title={modal.isNew ? 'Thêm mới danh mục' : 'Cập nhật danh mục'}
          onClose={() => setModal(null)}
          footer={
            <>
              <button className="btn gray" onClick={() => setModal(null)}>Hủy</button>
              <button className="btn" onClick={submitModal}>Lưu</button>
            </>
          }
        >
          {modal.kind === 'area' && (
            <div className="form-grid-2">
              <Field label="Mã khu vực"><input value={modal.data.areaCode} disabled={!modal.isNew} onChange={e => setModal({ ...modal, data: { ...modal.data, areaCode: e.target.value } })} /></Field>
              <Field label="Tên khu vực *"><input value={modal.data.areaName} onChange={e => setModal({ ...modal, data: { ...modal.data, areaName: e.target.value } })} /></Field>
              <Field label="Khu vực cha">
                <select value={modal.data.areaCodeParent || ''} onChange={e => setModal({ ...modal, data: { ...modal.data, areaCodeParent: e.target.value } })}>
                  <option value="">— Cấp gốc —</option>
                  {areas.filter(a => a.areaCode !== modal.data.areaCode).map(a => <option key={a.areaCode} value={a.areaCode}>{a.hlevelTitle}</option>)}
                </select>
              </Field>
              <Field label="Trạng thái">
                <select value={modal.data.flagActive || '1'} onChange={e => setModal({ ...modal, data: { ...modal.data, flagActive: e.target.value } })}>
                  <option value="1">Đang hoạt động</option><option value="0">Ngừng hoạt động</option>
                </select>
              </Field>
              <Field label="Mô tả" span={2}><input value={modal.data.areaDesc || ''} onChange={e => setModal({ ...modal, data: { ...modal.data, areaDesc: e.target.value } })} /></Field>
            </div>
          )}

          {modal.kind === 'cgroup' && (
            <div className="form-grid-2">
              <Field label="Mã nhóm KH"><input value={modal.data.customerGrpCode} disabled={!modal.isNew} onChange={e => setModal({ ...modal, data: { ...modal.data, customerGrpCode: e.target.value } })} /></Field>
              <Field label="Tên nhóm KH *"><input value={modal.data.customerGrpName} onChange={e => setModal({ ...modal, data: { ...modal.data, customerGrpName: e.target.value } })} /></Field>
              <Field label="Mô tả"><input value={modal.data.customerGrpDesc || ''} onChange={e => setModal({ ...modal, data: { ...modal.data, customerGrpDesc: e.target.value } })} /></Field>
              <Field label="Trạng thái">
                <select value={modal.data.flagActive || '1'} onChange={e => setModal({ ...modal, data: { ...modal.data, flagActive: e.target.value } })}>
                  <option value="1">Đang hoạt động</option><option value="0">Ngừng hoạt động</option>
                </select>
              </Field>
            </div>
          )}

          {modal.kind === 'csource' && (
            <div className="form-grid-2">
              <Field label="Mã nguồn KH"><input value={modal.data.customerSourceCode} disabled={!modal.isNew} onChange={e => setModal({ ...modal, data: { ...modal.data, customerSourceCode: e.target.value } })} /></Field>
              <Field label="Tên nguồn KH *"><input value={modal.data.customerSourceName} onChange={e => setModal({ ...modal, data: { ...modal.data, customerSourceName: e.target.value } })} /></Field>
              <Field label="Mô tả"><input value={modal.data.customerSourceDesc || ''} onChange={e => setModal({ ...modal, data: { ...modal.data, customerSourceDesc: e.target.value } })} /></Field>
              <Field label="Trạng thái">
                <select value={modal.data.flagActive || '1'} onChange={e => setModal({ ...modal, data: { ...modal.data, flagActive: e.target.value } })}>
                  <option value="1">Đang hoạt động</option><option value="0">Ngừng hoạt động</option>
                </select>
              </Field>
            </div>
          )}

          {modal.kind === 'dfield' && (
            <div className="form-grid-2">
              <Field label="Mã trường"><input value={modal.data.code} disabled={!modal.isNew} onChange={e => setModal({ ...modal, data: { ...modal.data, code: e.target.value } })} /></Field>
              <Field label="Tiêu đề hiển thị *"><input value={modal.data.title} onChange={e => setModal({ ...modal, data: { ...modal.data, title: e.target.value } })} /></Field>
              <Field label="Kiểu dữ liệu">
                <select value={modal.data.dataType} onChange={e => setModal({ ...modal, data: { ...modal.data, dataType: Number(e.target.value) } })}>
                  <option value={1}>String</option><option value={2}>Int</option><option value={3}>Double</option>
                  <option value={4}>Bool</option><option value={5}>DateTime</option><option value={6}>Date</option>
                </select>
              </Field>
              <Field label="Giá trị mặc định"><input value={modal.data.defaultValue || ''} onChange={e => setModal({ ...modal, data: { ...modal.data, defaultValue: e.target.value } })} /></Field>
            </div>
          )}

          {modal.kind === 'province' && (
            <div className="form-grid-2">
              <Field label="Mã Tỉnh/TP"><input value={modal.data.provinceCode} disabled={!modal.isNew} onChange={e => setModal({ ...modal, data: { ...modal.data, provinceCode: e.target.value } })} /></Field>
              <Field label="Tên Tỉnh/TP *"><input value={modal.data.provinceName} onChange={e => setModal({ ...modal, data: { ...modal.data, provinceName: e.target.value } })} /></Field>
              <Field label="Trạng thái">
                <select value={modal.data.flagActive || '1'} onChange={e => setModal({ ...modal, data: { ...modal.data, flagActive: e.target.value } })}>
                  <option value="1">Đang hoạt động</option><option value="0">Ngừng hoạt động</option>
                </select>
              </Field>
            </div>
          )}

          {modal.kind === 'district' && (
            <div className="form-grid-2">
              <Field label="Tỉnh/TP *">
                <select value={modal.data.provinceCode} onChange={e => setModal({ ...modal, data: { ...modal.data, provinceCode: e.target.value } })}>
                  {provinces.map(p => <option key={p.provinceCode} value={p.provinceCode}>{p.provinceName}</option>)}
                </select>
              </Field>
              <Field label="Mã Quận/Huyện"><input value={modal.data.districtCode} disabled={!modal.isNew} onChange={e => setModal({ ...modal, data: { ...modal.data, districtCode: e.target.value } })} /></Field>
              <Field label="Tên Quận/Huyện *"><input value={modal.data.districtName} onChange={e => setModal({ ...modal, data: { ...modal.data, districtName: e.target.value } })} /></Field>
              <Field label="Trạng thái">
                <select value={modal.data.flagActive || '1'} onChange={e => setModal({ ...modal, data: { ...modal.data, flagActive: e.target.value } })}>
                  <option value="1">Đang hoạt động</option><option value="0">Ngừng hoạt động</option>
                </select>
              </Field>
            </div>
          )}

          {modal.kind === 'ward' && (
            <div className="form-grid-2">
              <Field label="Tỉnh/TP *">
                <select value={modal.data.provinceCode} onChange={e => setModal({ ...modal, data: { ...modal.data, provinceCode: e.target.value } })}>
                  {provinces.map(p => <option key={p.provinceCode} value={p.provinceCode}>{p.provinceName}</option>)}
                </select>
              </Field>
              <Field label="Quận/Huyện *">
                <select value={modal.data.districtCode} onChange={e => setModal({ ...modal, data: { ...modal.data, districtCode: e.target.value } })}>
                  {districts.map(d => <option key={d.districtCode} value={d.districtCode}>{d.districtName}</option>)}
                </select>
              </Field>
              <Field label="Mã Phường/Xã"><input value={modal.data.wardCode} disabled={!modal.isNew} onChange={e => setModal({ ...modal, data: { ...modal.data, wardCode: e.target.value } })} /></Field>
              <Field label="Tên Phường/Xã *"><input value={modal.data.wardName} onChange={e => setModal({ ...modal, data: { ...modal.data, wardName: e.target.value } })} /></Field>
            </div>
          )}

          {modal.kind === 'gov' && (
            <div className="form-grid-2">
              <Field label="Mã loại giấy tờ"><input value={modal.data.govIdType} disabled={!modal.isNew} onChange={e => setModal({ ...modal, data: { ...modal.data, govIdType: e.target.value } })} /></Field>
              <Field label="Tên loại giấy tờ *"><input value={modal.data.govIdTypeName} onChange={e => setModal({ ...modal, data: { ...modal.data, govIdTypeName: e.target.value } })} /></Field>
              <Field label="Ghi chú"><input value={modal.data.remark || ''} onChange={e => setModal({ ...modal, data: { ...modal.data, remark: e.target.value } })} /></Field>
              <Field label="Trạng thái">
                <select value={modal.data.flagActive || '1'} onChange={e => setModal({ ...modal, data: { ...modal.data, flagActive: e.target.value } })}>
                  <option value="1">Đang hoạt động</option><option value="0">Ngừng hoạt động</option>
                </select>
              </Field>
            </div>
          )}
        </Modal>
      )}
    </>
  )
}
