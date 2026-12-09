import React, { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api, fmtMoney, getApiKey, getOrgName, setApiKey } from '../api'
import { DetailDrawer, Field, Flash, Modal, Pagination, PopupPickerModal } from '../components/UiKit'
import { useVinaPageExport } from '../vinacore-ui/index.js'

const GROUP_TABS = ['groups', 'import_groups', 'import_products', 'bulk_diff', 'catalog_org']

export default function GroupsImportPage({ onOrgChanged }) {
  const [searchParams, setSearchParams] = useSearchParams()
  const urlTab = searchParams.get('tab')
  const [tab, setTabState] = useState(() => (GROUP_TABS.includes(urlTab) ? urlTab : 'groups')) // groups | import_groups | import_products | catalog_org

  useEffect(() => {
    if (urlTab && GROUP_TABS.includes(urlTab) && urlTab !== tab) {
      setTabState(urlTab)
    }
  }, [urlTab])

  const setTab = (next) => {
    setTabState(next)
    setSearchParams({ tab: next }, { replace: true })
  }
  const [msg, setMsg] = useState(null)

  // Groups CRUD
  const [groups, setGroups] = useState([])
  const [gCode, setGCode] = useState('')
  const [gName, setGName] = useState('')
  const [editG, setEditG] = useState(null)
  const [detailG, setDetailG] = useState(null)
  const [detailPub, setDetailPub] = useState(null)

  // Bulk Import Groups
  const [grpRows, setGrpRows] = useState([
    { code: 'NOITHAT', name: 'Nội thất ô tô' },
    { code: 'NGOAITHAT', name: 'Ngoại thất & Thân vỏ' }
  ])

  // Bulk Import Products
  const [prodRows, setProdRows] = useState([
    { code: 'PT-IMP-001', name: 'Thảm lót sàn TPE 5D', groupCode: 'BDG', uom: 'bộ', costPrice: 750000, salePrice: 1250000 },
    { code: 'PT-IMP-002', name: 'Cần gạt mưa Silicon 24"', groupCode: 'BDG', uom: 'cái', costPrice: 95000, salePrice: 185000 }
  ])
  const [groupPickerRowIdx, setGroupPickerRowIdx] = useState(null)

  // Bulk Attribute / Price Preview & Diff
  const [bulkText, setBulkText] = useState(
    'PT-LOC-DAU,Lọc dầu động cơ,BDG,MOBIS,cái,VAT10,85000,165000,850,Bảo hành=12 tháng|Xuất xứ=Hàn Quốc\n' +
    'PT-BUGI,Bugi đánh lửa Iridium,DIEN,DENSO,cái,VAT10,90000,175000,120,Loại=Iridium TT|Khe hở=1.0mm\n' +
    'PT-NEW-TPMS,Cảm biến áp suất lốp TPMS,DIEN,BOSCH,bộ,VAT8,680000,990000,350,Tần số=433.92MHz'
  )
  const [previewData, setPreviewData] = useState(null)
  const [bulkLoading, setBulkLoading] = useState(false)
  const [grpPage, setGrpPage] = useState(1)
  const [grpPageSize, setGrpPageSize] = useState(15)

  // Public catalog & Org
  const [pubQ, setPubQ] = useState('')
  const [pubRows, setPubRows] = useState([])
  const [orgNameInput, setOrgNameInput] = useState('')
  const [curApiKey, setCurApiKey] = useState(getApiKey())
  const [curOrgLabel, setCurOrgLabel] = useState(getOrgName())

  const loadGroups = async () => {
    try {
      const r = await api.groups()
      setGroups(r.data || [])
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const loadPublic = async (q = pubQ) => {
    try {
      const r = await api.publicProducts(q)
      setPubRows(r.data || [])
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  useEffect(() => { loadGroups(); loadPublic('') }, [])

  const createGroup = async () => {
    if (!gName.trim()) { setMsg({ ok: false, text: 'Cần nhập tên nhóm sản phẩm.' }); return }
    try {
      await api.createGroup({ code: gCode.trim().toUpperCase(), name: gName.trim() })
      setGCode(''); setGName('')
      setMsg({ ok: true, text: 'Đã tạo nhóm sản phẩm mới!' })
      loadGroups()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const saveEditGroup = async () => {
    if (!editG) return
    try {
      await api.updateGroup(editG.id, { code: editG.code, name: editG.name })
      setEditG(null)
      setMsg({ ok: true, text: 'Đã cập nhật nhóm sản phẩm!' })
      loadGroups()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const removeGroup = async (g) => {
    try {
      await api.deleteGroup(g.id)
      setMsg({ ok: true, text: `Đã xóa nhóm "${g.name}"!` })
      loadGroups()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const submitImportGroups = async () => {
    try {
      const clean = grpRows.filter(r => r.code?.trim())
      const res = await api.importGroups(clean)
      setMsg({ ok: true, text: `Import nhóm hoàn tất: Thêm ${res.data.added}, Bỏ qua trùng ${res.data.skipped} (Tổng ${res.data.total}).` })
      loadGroups()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const submitImportProducts = async () => {
    try {
      const clean = prodRows.filter(r => r.code?.trim()).map(r => ({
        code: r.code.trim(),
        name: r.name?.trim() || r.code.trim(),
        groupCode: r.groupCode?.trim() || null,
        uom: r.uom?.trim() || 'cái',
        costPrice: Number(r.costPrice) || 0,
        salePrice: Number(r.salePrice) || 0
      }))
      const res = await api.importProducts(clean)
      setMsg({ ok: true, text: `Import sản phẩm hoàn tất: Thêm ${res.data.added}, Bỏ qua trùng ${res.data.skipped} (Tổng ${res.data.total}).` })
      loadPublic()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const registerNewOrg = async () => {
    if (!orgNameInput.trim()) { setMsg({ ok: false, text: 'Cần nhập tên tổ chức / tenant.' }); return }
    try {
      const res = await api.registerOrg(orgNameInput.trim())
      setApiKey(res.data.apiKey, orgNameInput.trim())
      setCurApiKey(res.data.apiKey)
      setCurOrgLabel(orgNameInput.trim())
      setOrgNameInput('')
      setMsg({ ok: true, text: `Đã tạo & chuyển sang tenant mới (${res.data.apiKey}).` })
      onOrgChanged && onOrgChanged()
      loadGroups(); loadPublic()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const resetOrg = () => {
    setApiKey('', '')
    setCurApiKey('')
    setCurOrgLabel('Demo PIM (Mặc định)')
    setMsg({ ok: true, text: 'Đã quay về tổ chức mặc định (Demo PIM).' })
    onOrgChanged && onOrgChanged()
    loadGroups(); loadPublic()
  }

  const parseBulkRows = () => {
    return bulkText
      .split(/\r?\n/)
      .map(l => l.trim())
      .filter(Boolean)
      .map(line => {
        const parts = line.split(',').map(p => p.trim())
        const attrs = {}
        if (parts[9]) {
          parts[9].split('|').forEach(pair => {
            const idx = pair.indexOf('=')
            if (idx > 0) attrs[pair.slice(0, idx).trim()] = pair.slice(idx + 1).trim()
          })
        }
        return {
          code: parts[0] || '',
          name: parts[1] || null,
          groupCode: parts[2] || null,
          brandCode: parts[3] || null,
          uom: parts[4] || null,
          vatRateCode: parts[5] || null,
          costPrice: parts[6] !== undefined && parts[6] !== '' ? Number(parts[6]) : null,
          salePrice: parts[7] !== undefined && parts[7] !== '' ? Number(parts[7]) : null,
          weightGram: parts[8] !== undefined && parts[8] !== '' ? Number(parts[8]) : null,
          attributes: Object.keys(attrs).length > 0 ? attrs : null
        }
      })
  }

  const runBulkPreview = async () => {
    setBulkLoading(true)
    try {
      const r = await api.bulkImportPreview(parseBulkRows())
      setPreviewData(r.data)
      setMsg({ ok: true, text: `Đã phân tích Diff: ${r.data.summary.createCount} tạo mới, ${r.data.summary.updateCount} cập nhật, ${r.data.summary.errorCount} lỗi.` })
    } catch (e) { setMsg({ ok: false, text: e.message }) }
    finally { setBulkLoading(false) }
  }

  const runBulkCommit = async () => {
    setBulkLoading(true)
    try {
      const r = await api.bulkImportCommit(parseBulkRows())
      setMsg({ ok: true, text: r.data.message })
      await runBulkPreview()
      loadPublic()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
    finally { setBulkLoading(false) }
  }

  useVinaPageExport(
    tab === 'groups'
      ? {
          title: 'Danh mục Nhóm sản phẩm',
          onExportExcel: () => api.exportTableExcel({
            title: 'Danh mục Nhóm sản phẩm (Product Groups)',
            fileName: 'MiniPIM-Groups.xlsx',
            headers: ['ID', 'Mã nhóm', 'Tên nhóm sản phẩm'],
            rows: groups.map(g => [g.id, g.code, g.name])
          }),
          onExportPdf: () => api.exportTablePdf({
            title: 'DANH MỤC NHÓM SẢN PHẨM',
            fileName: 'MiniPIM-Groups.pdf',
            headers: ['ID', 'Mã nhóm', 'Tên nhóm sản phẩm'],
            rows: groups.map(g => [g.id, g.code, g.name])
          })
        }
      : tab === 'import_groups'
        ? {
            title: 'Mẫu Nhập Nhóm sản phẩm hàng loạt',
            onExportExcel: () => api.exportTableExcel({
              title: 'Bảng Nhập Nhóm sản phẩm hàng loạt',
              fileName: 'MiniPIM-Import-Groups.xlsx',
              headers: ['Mã nhóm (Code)', 'Tên nhóm (Name)'],
              rows: grpRows.map(r => [r.code || '', r.name || ''])
            }),
            onExportPdf: () => api.exportTablePdf({
              title: 'BẢNG NHẬP NHÓM SẢN PHẨM HÀNG LOẠT',
              fileName: 'MiniPIM-Import-Groups.pdf',
              headers: ['Mã nhóm (Code)', 'Tên nhóm (Name)'],
              rows: grpRows.map(r => [r.code || '—', r.name || '—'])
            })
          }
        : tab === 'import_products'
          ? {
              title: 'Mẫu Nhập Sản phẩm hàng loạt',
              onExportExcel: () => api.exportTableExcel({
                title: 'Bảng Nhập Sản phẩm hàng loạt',
                fileName: 'MiniPIM-Import-Products.xlsx',
                headers: ['Mã SKU', 'Tên hàng hóa', 'Mã nhóm', 'ĐVT', 'Giá mua', 'Giá bán'],
                rows: prodRows.map(r => [r.code || '', r.name || '', r.groupCode || '', r.uom || 'cái', Number(r.costPrice) || 0, Number(r.salePrice) || 0])
              }),
              onExportPdf: () => api.exportTablePdf({
                title: 'BẢNG NHẬP SẢN PHẨM HÀNG LOẠT',
                fileName: 'MiniPIM-Import-Products.pdf',
                headers: ['Mã SKU', 'Tên hàng hóa', 'Nhóm', 'ĐVT', 'Giá mua', 'Giá bán'],
                rows: prodRows.map(r => [r.code || '—', r.name || '—', r.groupCode || '—', r.uom || 'cái', fmtMoney(r.costPrice), fmtMoney(r.salePrice)])
              })
            }
          : tab === 'bulk_diff'
            ? {
                title: 'Đối chiếu Diff Import Thuộc tính & Giá',
                onExportExcel: () => {
                  const rowsToExport = previewData?.items?.length
                    ? previewData.items.map(it => [it.rowIndex, it.code || '—', it.action, (it.diffs || []).map(d => `${d.field}: ${d.oldValue} -> ${d.newValue}`).join('; ') || '—', [...(it.errors || []), ...(it.warnings || [])].join('; ') || 'Hợp lệ'])
                    : parseBulkRows().map((r, idx) => [idx + 1, r.code, 'PREVIEW', `${r.name || ''} · Giá bán ${r.salePrice ?? 0}`, r.brandCode || '—'])
                  return api.exportTableExcel({
                    title: 'Đối chiếu Diff Import Thuộc tính & Bảng giá',
                    fileName: 'MiniPIM-Bulk-Diff.xlsx',
                    headers: ['STT', 'Mã SKU', 'Hành động / Trạng thái', 'Chi tiết Diff', 'Cảnh báo / Ghi chú'],
                    rows: rowsToExport
                  })
                },
                onExportPdf: () => {
                  const rowsToExport = previewData?.items?.length
                    ? previewData.items.map(it => [it.rowIndex, it.code || '—', it.action, (it.diffs || []).map(d => `${d.field}: ${d.oldValue} -> ${d.newValue}`).join('; ') || '—', [...(it.errors || []), ...(it.warnings || [])].join('; ') || 'OK'])
                    : parseBulkRows().map((r, idx) => [idx + 1, r.code, 'STAGED', `${r.name || ''} (${r.salePrice ?? 0})`, r.brandCode || '—'])
                  return api.exportTablePdf({
                    title: 'BÁO CÁO ĐỐI CHIẾU DIFF IMPORT HÀNG LOẠT',
                    fileName: 'MiniPIM-Bulk-Diff.pdf',
                    headers: ['STT', 'Mã SKU', 'Hành động', 'Chi tiết Diff', 'Cảnh báo'],
                    rows: rowsToExport
                  })
                }
              }
            : {
                title: 'Danh mục Hàng hóa Công khai & Tổ chức',
                onExportExcel: () => api.exportTableExcel({
                  title: `Danh mục Công khai — ${curOrgLabel}`,
                  fileName: 'MiniPIM-Public-Catalog.xlsx',
                  headers: ['Mã SKU', 'Tên sản phẩm', 'Nhóm hàng', 'Giá bán niêm yết'],
                  rows: pubRows.map(p => [p.code, p.name, p.group || '—', Number(p.salePrice) || 0])
                }),
                onExportPdf: () => api.exportTablePdf({
                  title: `DANH MỤC HÀNG HÓA CÔNG KHAI — ${curOrgLabel}`,
                  fileName: 'MiniPIM-Public-Catalog.pdf',
                  headers: ['Mã SKU', 'Tên sản phẩm', 'Nhóm hàng', 'Giá bán'],
                  rows: pubRows.map(p => [p.code, p.name, p.group || '—', fmtMoney(p.salePrice)])
                })
              },
    [tab, groups, grpRows, prodRows, previewData, bulkText, pubRows, curOrgLabel]
  )

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Nhóm hàng hóa, Nhập liệu &amp; Danh mục Công khai</h1>
          <div className="muted" style={{ fontSize: 12 }}>Quản lý nhóm sản phẩm, nhập dữ liệu hàng loạt, tổ chức và danh mục công khai</div>
        </div>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="tabs">
        <button className={`tab-btn ${tab === 'groups' ? 'active' : ''}`} onClick={() => setTab('groups')}>1. Nhóm sản phẩm ({groups.length})</button>
        <button className={`tab-btn ${tab === 'import_groups' ? 'active' : ''}`} onClick={() => setTab('import_groups')}>2. Nhập Nhóm hàng loạt</button>
        <button className={`tab-btn ${tab === 'import_products' ? 'active' : ''}`} onClick={() => setTab('import_products')}>3. Nhập Sản phẩm hàng loạt</button>
        <button className={`tab-btn ${tab === 'bulk_diff' ? 'active' : ''}`} onClick={() => setTab('bulk_diff')}>4. Import Thuộc tính &amp; Giá (Preview &amp; Diff)</button>
        <button className={`tab-btn ${tab === 'catalog_org' ? 'active' : ''}`} onClick={() => setTab('catalog_org')}>5. Danh mục Công khai &amp; Tổ chức</button>
      </div>

      {tab === 'groups' && (
        <>
          <div className="card">
            <div className="row">
              <Field label="Mã nhóm (Code)"><input value={gCode} onChange={e => setGCode(e.target.value)} placeholder="VD: PHUKIEN" /></Field>
              <Field label="Tên nhóm sản phẩm *"><input value={gName} onChange={e => setGName(e.target.value)} placeholder="VD: Phụ kiện nội thất" /></Field>
              <div style={{ flex: 'none', alignSelf: 'flex-end' }}>
                <button className="btn" onClick={createGroup}>+ Thêm nhóm</button>
              </div>
            </div>
          </div>

          <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
            <div className="table-wrap">
              <table>
                <thead><tr><th>ID</th><th>Mã nhóm</th><th>Tên nhóm sản phẩm</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {groups.slice((grpPage - 1) * grpPageSize, grpPage * grpPageSize).map(g => (
                    <tr key={g.id} className="tr-click" onClick={() => setDetailG(g)}>
                      <td className="mono">{g.id}</td>
                      <td className="mono" style={{ fontWeight: 700 }}>{g.code}</td>
                      <td>{g.name}</td>
                      <td className="right" onClick={e => e.stopPropagation()}>
                        <button className="btn ghost sm" onClick={() => setEditG({ ...g })}>Sửa</button>{' '}
                        <button className="btn gray sm" onClick={() => removeGroup(g)}>Xóa</button>
                      </td>
                    </tr>
                  ))}
                  {groups.length === 0 && <tr><td colSpan={4} className="muted center">Chưa có nhóm sản phẩm.</td></tr>}
                </tbody>
              </table>
            </div>
            <Pagination total={groups.length} page={grpPage} pageSize={grpPageSize} onPageChange={setGrpPage} onPageSizeChange={s => { setGrpPageSize(s); setGrpPage(1) }} />
          </div>
        </>
      )}

      {tab === 'import_groups' && (
        <div className="card">
          <div className="toolbar">
            <div>
              <h2 style={{ margin: 0 }}>Nhập Nhóm sản phẩm hàng loạt</h2>
              <span className="muted" style={{ fontSize: 12 }}>Tự động bỏ qua mã nhóm đã tồn tại.</span>
            </div>
            <div className="sp" />
            <button className="btn ghost sm" onClick={() => setGrpRows([...grpRows, { code: '', name: '' }])}>+ Thêm dòng</button>
            <button className="btn" onClick={submitImportGroups}>Thực thi Import Nhóm</button>
          </div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Mã nhóm (Code) *</th><th>Tên nhóm (Name)</th><th></th></tr></thead>
              <tbody>
                {grpRows.map((r, i) => (
                  <tr key={i}>
                    <td><input value={r.code} onChange={e => setGrpRows(grpRows.map((x, j) => j === i ? { ...x, code: e.target.value } : x))} placeholder="VD: NHOM01" /></td>
                    <td><input value={r.name} onChange={e => setGrpRows(grpRows.map((x, j) => j === i ? { ...x, name: e.target.value } : x))} placeholder="Tên nhóm" /></td>
                    <td><button className="btn gray sm" onClick={() => setGrpRows(grpRows.filter((_, j) => j !== i))}>×</button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {tab === 'import_products' && (
        <div className="card">
          <div className="toolbar">
            <div>
              <h2 style={{ margin: 0 }}>Nhập Sản phẩm hàng loạt</h2>
              <span className="muted" style={{ fontSize: 12 }}>Tự động kiểm tra trùng mã SKU và ánh xạ nhóm hàng hóa.</span>
            </div>
            <div className="sp" />
            <button className="btn ghost sm" onClick={() => setProdRows([...prodRows, { code: '', name: '', groupCode: '', uom: 'cái', costPrice: 0, salePrice: 0 }])}>+ Thêm dòng</button>
            <button className="btn" onClick={submitImportProducts}>Thực thi Import Sản phẩm</button>
          </div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Mã SKU *</th><th>Tên hàng hóa *</th><th>Mã nhóm (GroupCode)</th><th>ĐVT</th><th className="right">Giá mua</th><th className="right">Giá bán</th><th></th></tr></thead>
              <tbody>
                {prodRows.map((r, i) => (
                  <tr key={i}>
                    <td><input value={r.code} onChange={e => setProdRows(prodRows.map((x, j) => j === i ? { ...x, code: e.target.value } : x))} /></td>
                    <td><input value={r.name} onChange={e => setProdRows(prodRows.map((x, j) => j === i ? { ...x, name: e.target.value } : x))} /></td>
                    <td>
                      <div className="input-group">
                        <input value={r.groupCode || ''} onChange={e => setProdRows(prodRows.map((x, j) => j === i ? { ...x, groupCode: e.target.value } : x))} />
                        <button type="button" className="btn ghost sm" onClick={() => setGroupPickerRowIdx(i)}>Chọn</button>
                      </div>
                    </td>
                    <td style={{ width: 90 }}><input value={r.uom} onChange={e => setProdRows(prodRows.map((x, j) => j === i ? { ...x, uom: e.target.value } : x))} /></td>
                    <td style={{ width: 120 }}><input type="number" value={r.costPrice} onChange={e => setProdRows(prodRows.map((x, j) => j === i ? { ...x, costPrice: e.target.value } : x))} /></td>
                    <td style={{ width: 120 }}><input type="number" value={r.salePrice} onChange={e => setProdRows(prodRows.map((x, j) => j === i ? { ...x, salePrice: e.target.value } : x))} /></td>
                    <td><button className="btn gray sm" onClick={() => setProdRows(prodRows.filter((_, j) => j !== i))}>×</button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {tab === 'bulk_diff' && (
        <div className="card">
          <div className="toolbar">
            <div>
              <h2 style={{ margin: 0 }}>Import Thuộc tính &amp; Bảng giá hàng loạt (Preview &amp; Diff Engine)</h2>
              <div className="muted" style={{ fontSize: 12 }}>
                Định dạng mỗi dòng CSV: <span className="mono">SKU,Tên SP,Nhóm,Hãng,ĐVT,VAT,Giá mua,Giá bán,Gram,Thuộc tính(Key=Val|Key2=Val2)</span>
              </div>
            </div>
            <div className="sp" />
            <button type="button" className="btn ghost sm" disabled={bulkLoading} onClick={runBulkPreview}>
              {bulkLoading ? 'Đang đối chiếu…' : '1. Xem trước & So sánh Diff'}
            </button>
            <button type="button" className="btn sm" disabled={bulkLoading || !previewData} onClick={runBulkCommit}>
              2. Xác nhận Áp dụng ({(previewData?.summary?.createCount ?? 0) + (previewData?.summary?.updateCount ?? 0)} dòng)
            </button>
          </div>

          <Field label="Dữ liệu CSV / Bảng cập nhật hàng loạt">
            <textarea rows={5} className="mono" value={bulkText} onChange={e => setBulkText(e.target.value)} />
          </Field>

          {previewData && (
            <div style={{ marginTop: 14 }}>
              <div className="kpi-grid">
                <div className="kpi"><div className="kpi-label">Tạo mới (CREATE)</div><div className="kpi-val" style={{ color: 'var(--ok)' }}>{previewData.summary.createCount}</div></div>
                <div className="kpi"><div className="kpi-label">Cập nhật (UPDATE)</div><div className="kpi-val" style={{ color: 'var(--info)' }}>{previewData.summary.updateCount}</div></div>
                <div className="kpi"><div className="kpi-label">Không đổi / Cảnh báo</div><div className="kpi-val">{previewData.summary.unchangedCount} / {previewData.summary.warningCount}</div></div>
                <div className="kpi"><div className="kpi-label">Lỗi chặn</div><div className="kpi-val" style={{ color: previewData.summary.errorCount > 0 ? 'var(--err)' : 'var(--ok)' }}>{previewData.summary.errorCount}</div></div>
              </div>
              <div className="table-wrap">
                <table>
                  <thead><tr><th>#</th><th>Mã SKU</th><th>Hành động</th><th>Chi tiết Thay đổi (Giá trị cũ → Giá trị mới)</th><th>Cảnh báo / Lỗi</th></tr></thead>
                  <tbody>
                    {(previewData.items || []).map(it => (
                      <tr key={it.rowIndex}>
                        <td className="mono">{it.rowIndex}</td>
                        <td className="mono"><b>{it.code || '—'}</b></td>
                        <td>
                          <span className={`badge ${it.action === 'CREATE' ? 'success' : it.action === 'UPDATE' ? 'info' : it.action === 'ERROR' ? 'danger' : 'secondary'}`}>
                            {it.action}
                          </span>
                        </td>
                        <td>
                          {(it.diffs || []).map((d, di) => (
                            <div key={di} style={{ fontSize: 12, marginBottom: 2 }}>
                              <b>{d.field}:</b> <span className="muted" style={{ textDecoration: 'line-through' }}>{d.oldValue}</span> → <span style={{ color: 'var(--ok)', fontWeight: 700 }}>{d.newValue}</span>
                            </div>
                          ))}
                          {(!it.diffs || it.diffs.length === 0) && <span className="muted">— Không thay đổi —</span>}
                        </td>
                        <td style={{ fontSize: 12 }}>
                          {(it.errors || []).map((er, ei) => <div key={ei} style={{ color: 'var(--err)' }}>{er}</div>)}
                          {(it.warnings || []).map((w, wi) => <div key={wi} style={{ color: 'var(--warn)' }}>{w}</div>)}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}
        </div>
      )}

      {tab === 'catalog_org' && (
        <div className="split-2">
          <div className="card">
            <h2>Tổ chức / Đơn vị vận hành</h2>
            <p className="muted">Đơn vị hiện tại: <b>{curOrgLabel}</b> {curApiKey && <span className="pill mono">{curApiKey}</span>}</p>
            <div className="row">
              <Field label="Đăng ký tổ chức mới">
                <input value={orgNameInput} onChange={e => setOrgNameInput(e.target.value)} placeholder="VD: Công ty TNHH Phụ tùng ABC" />
              </Field>
              <div style={{ flex: 'none', alignSelf: 'flex-end', display: 'flex', gap: 6 }}>
                <button className="btn sm" onClick={registerNewOrg}>Tạo & Chuyển</button>
                {curApiKey && <button className="btn gray sm" onClick={resetOrg}>Về mặc định</button>}
              </div>
            </div>
          </div>

          <div className="card">
            <div className="toolbar">
              <h2 style={{ margin: 0 }}>Danh mục Hàng hóa Công khai</h2>
              <div className="sp" />
              <input style={{ maxWidth: 180 }} value={pubQ} onChange={e => setPubQ(e.target.value)} placeholder="Lọc…" />
              <button className="btn sm" onClick={() => loadPublic(pubQ)}>Tải</button>
            </div>
            <div className="table-wrap" style={{ maxHeight: 340, overflowY: 'auto' }}>
              <table>
                <thead><tr><th>Code</th><th>Tên</th><th>Nhóm</th><th className="right">Giá bán</th></tr></thead>
                <tbody>
                  {pubRows.map(p => (
                    <tr key={p.code} className="tr-click" onClick={() => setDetailPub(p)}>
                      <td className="mono">{p.code}</td>
                      <td>{p.name}</td>
                      <td>{p.group || '—'}</td>
                      <td className="right">{fmtMoney(p.salePrice)}</td>
                    </tr>
                  ))}
                  {pubRows.length === 0 && <tr><td colSpan={4} className="muted center">Không có sản phẩm đang kinh doanh.</td></tr>}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}

      <DetailDrawer
        open={!!detailG}
        title={detailG ? `${detailG.code} — ${detailG.name}` : ''}
        subtitle="Chi tiết nhóm sản phẩm"
        onClose={() => setDetailG(null)}
        footer={detailG && (
          <>
            <button className="btn gray" onClick={() => setDetailG(null)}>Đóng</button>
            <button className="btn danger" onClick={() => { const cur = detailG; setDetailG(null); removeGroup(cur) }}>Xóa</button>
            <button className="btn" onClick={() => { const cur = detailG; setDetailG(null); setEditG({ ...cur }) }}>Chỉnh sửa</button>
          </>
        )}
      >
        {detailG && (
          <div className="dl">
            <div className="dl-item"><span className="k">ID hệ thống</span><span className="v mono">{detailG.id}</span></div>
            <div className="dl-item"><span className="k">Mã nhóm</span><span className="v mono">{detailG.code}</span></div>
            <div className="dl-item"><span className="k">Tên nhóm sản phẩm</span><span className="v">{detailG.name}</span></div>
          </div>
        )}
      </DetailDrawer>

      <DetailDrawer
        open={!!detailPub}
        title={detailPub ? `${detailPub.code} — ${detailPub.name}` : ''}
        subtitle="Thông tin sản phẩm trong danh mục công khai"
        onClose={() => setDetailPub(null)}
        footer={<button className="btn gray" onClick={() => setDetailPub(null)}>Đóng</button>}
      >
        {detailPub && (
          <div className="dl">
            <div className="dl-item"><span className="k">Mã SKU</span><span className="v mono">{detailPub.code}</span></div>
            <div className="dl-item"><span className="k">Tên hàng hóa</span><span className="v">{detailPub.name}</span></div>
            <div className="dl-item"><span className="k">Nhóm hàng</span><span className="v">{detailPub.group || '—'}</span></div>
            <div className="dl-item"><span className="k">Đơn vị tính</span><span className="v">{detailPub.uom || '—'}</span></div>
            <div className="dl-item"><span className="k">Barcode</span><span className="v mono">{detailPub.barcode || '—'}</span></div>
            <div className="dl-item"><span className="k">Giá bán</span><span className="v tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(detailPub.salePrice)}</span></div>
          </div>
        )}
      </DetailDrawer>

      {editG && (
        <Modal
          title={`Sửa nhóm sản phẩm: ${editG.code}`}
          onClose={() => setEditG(null)}
          footer={
            <>
              <button className="btn gray" onClick={() => setEditG(null)}>Hủy</button>
              <button className="btn" onClick={saveEditGroup}>Lưu</button>
            </>
          }
        >
          <div className="form-grid-2">
            <Field label="Mã nhóm"><input value={editG.code} onChange={e => setEditG({ ...editG, code: e.target.value })} /></Field>
            <Field label="Tên nhóm *"><input value={editG.name} onChange={e => setEditG({ ...editG, name: e.target.value })} /></Field>
          </div>
        </Modal>
      )}

      {groupPickerRowIdx !== null && (
        <PopupPickerModal
          title="Chọn Nhóm hàng hóa cho dòng Import"
          rows={groups}
          rowKey={r => r.code}
          columns={[
            { label: 'Mã nhóm', key: 'code', mono: true },
            { label: 'Tên nhóm', key: 'name' }
          ]}
          onPick={g => {
            setProdRows(prodRows.map((x, j) => j === groupPickerRowIdx ? { ...x, groupCode: g.code } : x))
            setGroupPickerRowIdx(null)
          }}
          onClose={() => setGroupPickerRowIdx(null)}
        />
      )}
    </>
  )
}
