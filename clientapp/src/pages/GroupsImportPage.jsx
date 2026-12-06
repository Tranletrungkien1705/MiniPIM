import React, { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api, fmtMoney, getApiKey, getOrgName, setApiKey } from '../api'
import { DetailDrawer, Field, Flash, Modal, PopupPickerModal } from '../components/UiKit'

const GROUP_TABS = ['groups', 'import_groups', 'import_products', 'catalog_org']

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
        <button className={`tab-btn ${tab === 'catalog_org' ? 'active' : ''}`} onClick={() => setTab('catalog_org')}>4. Danh mục Công khai &amp; Tổ chức</button>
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
            <table>
              <thead><tr><th>ID</th><th>Mã nhóm</th><th>Tên nhóm sản phẩm</th><th className="right">Thao tác</th></tr></thead>
              <tbody>
                {groups.map(g => (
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
