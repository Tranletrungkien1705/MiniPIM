/**
 * MediaManagerPage.jsx — Kho quản lý Tài nguyên &amp; CKFinder Connector.
 * Port 1:1 từ:
 * - Content/plugin/ckfinder/_samples/aspx/standalone.aspx
 * - Content/plugin/ckfinder/core/connector/aspx/connector.aspx
 * - Content/plugin/ckfinder/_samples/aspx/popup.aspx &amp; popups.aspx
 */
import React, { useEffect, useMemo, useState } from 'react'
import { api, fmtDateTime } from '../api'
import { Field, Flash, Modal } from '../components/UiKit'
import { Icon } from '../components/EnterprisePrimitives'
import MediaPickerModal from '../components/MediaPickerModal'

/**
 * Trang Quản lý Tài nguyên Media &amp; CKFinder Connector.
 */
export default function MediaManagerPage() {
  const [tab, setTab] = useState('standalone') // standalone | popups | connector
  const [msg, setMsg] = useState(null)

  const [resourceType, setResourceType] = useState('Images')
  const [folderPath, setFolderPath] = useState('/')
  const [q, setQ] = useState('')
  const [allAssets, setAllAssets] = useState([])
  const [selectedAsset, setSelectedAsset] = useState(null)

  // Modals
  const [newFolderOpen, setNewFolderOpen] = useState(false)
  const [newFolderName, setNewFolderName] = useState('')
  const [renameModal, setRenameModal] = useState(null)
  const [quickSvgOpen, setQuickSvgOpen] = useState(false)
  const [svgForm, setSvgForm] = useState({ fileName: 'mau-tem-nhan.svg', title: 'TEM PHỤ TÙNG OEM', description: 'Tài nguyên vector tạo nhanh' })

  // Popup / Popups Demo State
  const [pickerMode, setPickerMode] = useState(null) // 'single' | 'multi'
  const [pickedSingle, setPickedSingle] = useState(null)
  const [pickedMulti, setPickedMulti] = useState([])

  // Connector Console State
  const [connCmd, setConnCmd] = useState('Init')
  const [connResult, setConnResult] = useState(null)

  const loadAssets = async () => {
    try {
      const r = await api.mediaList({ resourceType, q: q.trim() })
      setAllAssets(r.data?.items || [])
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  useEffect(() => {
    loadAssets()
  }, [resourceType])

  const folderList = useMemo(() => {
    const folders = allAssets.filter(x => x.isFolder)
    const set = new Set(['/'])
    folders.forEach(f => set.add(f.urlPath || (f.folderPath === '/' ? `/${f.fileName}/` : `${f.folderPath}${f.fileName}/`)))
    return Array.from(set).sort()
  }, [allAssets])

  const visibleFiles = useMemo(() => {
    const kw = q.trim().toLowerCase()
    return allAssets.filter(x => !x.isFolder && x.folderPath === folderPath && (!kw || `${x.fileName} ${x.description || ''}`.toLowerCase().includes(kw)))
  }, [allAssets, folderPath, q])

  const handleFileUpload = async (e) => {
    const file = e.target.files?.[0]
    if (!file) return
    try {
      const r = await api.uploadMediaFile(file, resourceType, folderPath, '')
      setMsg({ ok: true, text: `Đã tải lên "${r.data?.asset?.fileName || file.name}" thành công!` })
      await loadAssets()
    } catch (ex) {
      setMsg({ ok: false, text: ex.message })
    } finally {
      e.target.value = ''
    }
  }

  const createFolder = async () => {
    if (!newFolderName.trim()) return
    try {
      await api.createMediaFolder({ resourceType, parentFolder: folderPath, folderName: newFolderName.trim() })
      setMsg({ ok: true, text: `Đã tạo thư mục "${newFolderName.trim()}"!` })
      setNewFolderName('')
      setNewFolderOpen(false)
      await loadAssets()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const createQuickSvg = async () => {
    try {
      const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="360" height="220" viewBox="0 0 360 220"><rect width="360" height="220" rx="14" fill="#059669"/><text x="180" y="106" text-anchor="middle" font-family="sans-serif" font-size="20" font-weight="800" fill="#ffffff">${svgForm.title}</text><text x="180" y="136" text-anchor="middle" font-family="monospace" font-size="12" fill="#d1fae5">${svgForm.fileName}</text></svg>`
      await api.uploadMediaJson({
        resourceType: 'Images',
        folderPath,
        fileName: svgForm.fileName.endsWith('.svg') ? svgForm.fileName : `${svgForm.fileName}.svg`,
        contentType: 'image/svg+xml',
        textContent: svg,
        description: svgForm.description
      })
      setMsg({ ok: true, text: 'Đã tạo nhanh ảnh SVG trong kho Media!' })
      setQuickSvgOpen(false)
      await loadAssets()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const saveRename = async () => {
    if (!renameModal) return
    try {
      await api.updateMediaAsset(renameModal.id, { fileName: renameModal.fileName, description: renameModal.description })
      setMsg({ ok: true, text: 'Đã cập nhật thông tin tài nguyên!' })
      setRenameModal(null)
      await loadAssets()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const removeAsset = async (asset) => {
    try {
      await api.deleteMediaAsset(asset.id)
      if (selectedAsset?.id === asset.id) setSelectedAsset(null)
      setMsg({ ok: true, text: `Đã xóa "${asset.fileName}"!` })
      await loadAssets()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const runConnector = async (cmd = connCmd) => {
    try {
      const r = await api.mediaConnector({ command: cmd, type: resourceType, currentFolder: folderPath })
      setConnResult(r.data)
    } catch (e) {
      setConnResult({ error: e.message })
    }
  }

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Kho Tài nguyên Media &amp; CKFinder</h1>
          <div className="muted">port 1:1 standalone.aspx / connector.aspx / popup.aspx / popups.aspx — MediaAssets</div>
        </div>
        <div className="sp" />
        <button className="btn ghost sm" onClick={() => setPickerMode('single')}>Thử Popup (Đơn)</button>
        <button className="btn ghost sm" onClick={() => setPickerMode('multi')}>Thử Popups (Đa tệp)</button>
        <label className="btn sm" style={{ margin: 0, cursor: 'pointer' }}>
          <Icon name="plus" size={14} /> Tải tệp lên
          <input type="file" style={{ display: 'none' }} onChange={handleFileUpload} />
        </label>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="tabs">
        <button className={`tab-btn ${tab === 'standalone' ? 'active' : ''}`} onClick={() => setTab('standalone')}>1. Trình quản lý tệp (standalone.aspx)</button>
        <button className={`tab-btn ${tab === 'popups' ? 'active' : ''}`} onClick={() => setTab('popups')}>2. Bộ chọn Popup &amp; Popups (popup.aspx / popups.aspx)</button>
        <button className={`tab-btn ${tab === 'connector' ? 'active' : ''}`} onClick={() => { setTab('connector'); runConnector(connCmd) }}>3. CKFinder Connector API (connector.aspx)</button>
      </div>

      {tab === 'standalone' && (
        <div className="media-shell">
          <div className="card" style={{ padding: 14, alignSelf: 'start' }}>
            <div className="section-h" style={{ marginTop: 0 }}>
              <span>Nhóm tài nguyên</span>
            </div>
            <div style={{ display: 'flex', gap: 6, marginBottom: 12 }}>
              <button className={`btn sm ${resourceType === 'Images' ? '' : 'ghost'}`} style={{ flex: 1 }} onClick={() => { setResourceType('Images'); setFolderPath('/') }}>Images</button>
              <button className={`btn sm ${resourceType === 'Files' ? '' : 'ghost'}`} style={{ flex: 1 }} onClick={() => { setResourceType('Files'); setFolderPath('/') }}>Files</button>
            </div>

            <div className="section-h">
              <span>Thư mục</span>
              <button className="btn xs ghost" onClick={() => setNewFolderOpen(true)}>+ Tạo</button>
            </div>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
              {folderList.map(fp => (
                <button
                  key={fp}
                  type="button"
                  className={`btn sm ${folderPath === fp ? '' : 'gray'}`}
                  style={{ justifyContent: 'flex-start' }}
                  onClick={() => setFolderPath(fp)}
                >
                  <Icon name="folder" size={14} />
                  <span className="mono">{fp}</span>
                </button>
              ))}
            </div>

            {selectedAsset && (
              <div style={{ marginTop: 16, paddingTop: 12, borderTop: '1px solid var(--border)' }}>
                <div className="muted" style={{ fontWeight: 700, marginBottom: 6 }}>ShowFileInfo (Double-Click)</div>
                <div className="mono" style={{ fontSize: 11.5, wordBreak: 'break-all', marginBottom: 4 }}><b>URL:</b> {selectedAsset.urlPath}</div>
                <div className="muted" style={{ fontSize: 11.5 }}>Dung lượng: {(selectedAsset.sizeBytes / 1024).toFixed(2)} KB</div>
                <div className="muted" style={{ fontSize: 11.5 }}>Cập nhật: {fmtDateTime(selectedAsset.updatedAt)}</div>
              </div>
            )}
          </div>

          <div className="card">
            <div className="toolbar">
              <span className="pill mono">{resourceType}{folderPath}</span>
              <input style={{ maxWidth: 260 }} placeholder="Tìm tệp trong thư mục…" value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && loadAssets()} />
              <button className="btn ghost sm" onClick={loadAssets}>Lọc</button>
              <div className="sp" />
              {resourceType === 'Images' && (
                <button className="btn ghost sm" onClick={() => setQuickSvgOpen(true)}>+ Tạo mẫu ảnh SVG</button>
              )}
            </div>

            <div className="media-grid">
              {visibleFiles.map(f => {
                const isImg = f.resourceType === 'Images' || ['png', 'jpg', 'jpeg', 'gif', 'webp', 'svg', 'bmp'].includes(f.extension)
                return (
                  <div
                    key={f.id}
                    className={`media-card${selectedAsset?.id === f.id ? ' selected' : ''}`}
                    onClick={() => setSelectedAsset(f)}
                    onDoubleClick={() => setSelectedAsset(f)}
                  >
                    <div className="media-thumb">
                      {isImg ? (
                        <img src={f.urlPath} alt={f.fileName} />
                      ) : (
                        <div style={{ textAlign: 'center', color: 'var(--brand)' }}>
                          <Icon name="file" size={28} />
                          <div className="mono" style={{ fontSize: 11, marginTop: 4 }}>.{f.extension}</div>
                        </div>
                      )}
                    </div>
                    <div style={{ padding: '9px 10px', flex: 1, display: 'flex', flexDirection: 'column', gap: 4 }}>
                      <div className="mono" style={{ fontSize: 12, fontWeight: 700, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }} title={f.fileName}>{f.fileName}</div>
                      <div className="muted" style={{ fontSize: 11 }}>{(f.sizeBytes / 1024).toFixed(1)} KB · {f.createBy || 'system'}</div>
                      <div style={{ display: 'flex', gap: 4, marginTop: 'auto', paddingTop: 6 }}>
                        <a className="btn xs ghost" href={f.urlPath} target="_blank" rel="noreferrer" onClick={e => e.stopPropagation()}>Mở</a>
                        <button type="button" className="btn xs gray" onClick={e => { e.stopPropagation(); setRenameModal({ id: f.id, fileName: f.fileName, description: f.description || '' }) }}>Sửa</button>
                        <button type="button" className="btn xs danger" onClick={e => { e.stopPropagation(); removeAsset(f) }}>Xóa</button>
                      </div>
                    </div>
                  </div>
                )
              })}
              {visibleFiles.length === 0 && (
                <div className="muted center" style={{ gridColumn: '1 / -1', padding: 32 }}>
                  Thư mục <span className="mono">{folderPath}</span> chưa có tệp. Nhấn "Tải tệp lên" để thêm mới.
                </div>
              )}
            </div>
          </div>
        </div>
      )}

      {tab === 'popups' && (
        <div className="split-2">
          <div className="card">
            <h2 style={{ marginTop: 0 }}>Chế độ Popup Chọn Đơn (popup.aspx)</h2>
            <p className="muted">Dùng khi chọn 1 ảnh đại diện cho Hàng hóa (Mst_Product) hoặc Ảnh đại diện Khách hàng (Mst_Customer).</p>
            <button className="btn" onClick={() => setPickerMode('single')}>Mở CKFinder Popup (Chọn 1 ảnh)</button>
            {pickedSingle && (
              <div style={{ marginTop: 14, padding: 12, borderRadius: 10, background: 'var(--brand-soft)', border: '1px solid var(--brand-border)' }}>
                <div><b>Tệp đã chọn:</b> <span className="mono">{pickedSingle.fileName}</span></div>
                <div className="mono" style={{ fontSize: 12, marginTop: 4 }}>{pickedSingle.urlPath}</div>
              </div>
            )}
          </div>

          <div className="card">
            <h2 style={{ marginTop: 0 }}>Chế độ Popups Chọn Đa Tệp (popups.aspx)</h2>
            <p className="muted">Dùng khi đính kèm nhiều ảnh sản phẩm (tối đa 5 ảnh ProductImagePathList) hoặc nhiều tài liệu kỹ thuật (ProductFilePathList).</p>
            <button className="btn" onClick={() => setPickerMode('multi')}>Mở CKFinder Popups (Chọn nhiều tệp)</button>
            {pickedMulti.length > 0 && (
              <ul style={{ marginTop: 12, paddingLeft: 18 }}>
                {pickedMulti.map(x => (
                  <li key={x.id} className="mono" style={{ fontSize: 12 }}>{x.fileName} — {x.urlPath}</li>
                ))}
              </ul>
            )}
          </div>
        </div>
      )}

      {tab === 'connector' && (
        <div className="card">
          <div className="toolbar">
            <h2 style={{ margin: 0 }}>CKFinder Connector Diagnostics (connector.aspx)</h2>
            <div className="sp" />
            {['Init', 'GetFolders', 'GetFiles'].map(c => (
              <button key={c} className={`btn sm ${connCmd === c ? '' : 'ghost'}`} onClick={() => { setConnCmd(c); runConnector(c) }}>
                ?command={c}
              </button>
            ))}
          </div>
          <pre style={{ background: '#0f172a', color: '#e2e8f0', padding: 14, borderRadius: 10, overflowX: 'auto', fontSize: 12.5, margin: 0 }}>
            {JSON.stringify(connResult, null, 2)}
          </pre>
        </div>
      )}

      {newFolderOpen && (
        <Modal
          title="Tạo thư mục mới"
          onClose={() => setNewFolderOpen(false)}
          footer={
            <>
              <button className="btn gray" onClick={() => setNewFolderOpen(false)}>Hủy</button>
              <button className="btn" onClick={createFolder}>Tạo thư mục</button>
            </>
          }
        >
          <Field label={`Tên thư mục mới trong ${resourceType}${folderPath}`}>
            <input value={newFolderName} onChange={e => setNewFolderName(e.target.value)} placeholder="VD: PhuTungMoi" />
          </Field>
        </Modal>
      )}

      {quickSvgOpen && (
        <Modal
          title="Tạo nhanh ảnh vector SVG"
          onClose={() => setQuickSvgOpen(false)}
          footer={
            <>
              <button className="btn gray" onClick={() => setQuickSvgOpen(false)}>Hủy</button>
              <button className="btn" onClick={createQuickSvg}>Lưu vào Media</button>
            </>
          }
        >
          <div className="form-grid">
            <Field label="Tên tệp (.svg)"><input value={svgForm.fileName} onChange={e => setSvgForm({ ...svgForm, fileName: e.target.value })} /></Field>
            <Field label="Tiêu đề hiển thị"><input value={svgForm.title} onChange={e => setSvgForm({ ...svgForm, title: e.target.value })} /></Field>
            <Field label="Mô tả" span={2}><input value={svgForm.description} onChange={e => setSvgForm({ ...svgForm, description: e.target.value })} /></Field>
          </div>
        </Modal>
      )}

      {renameModal && (
        <Modal
          title="Cập nhật tên &amp; mô tả tệp"
          onClose={() => setRenameModal(null)}
          footer={
            <>
              <button className="btn gray" onClick={() => setRenameModal(null)}>Hủy</button>
              <button className="btn" onClick={saveRename}>Lưu thay đổi</button>
            </>
          }
        >
          <div className="form-grid">
            <Field label="Tên tệp"><input value={renameModal.fileName} onChange={e => setRenameModal({ ...renameModal, fileName: e.target.value })} /></Field>
            <Field label="Mô tả"><input value={renameModal.description} onChange={e => setRenameModal({ ...renameModal, description: e.target.value })} /></Field>
          </div>
        </Modal>
      )}

      <MediaPickerModal
        open={pickerMode === 'single'}
        multi={false}
        onPick={a => { setPickedSingle(a); setPickerMode(null); setMsg({ ok: true, text: `Popup đã chọn: ${a.urlPath}` }) }}
        onClose={() => setPickerMode(null)}
      />

      <MediaPickerModal
        open={pickerMode === 'multi'}
        multi
        onPickMany={list => { setPickedMulti(list); setPickerMode(null); setMsg({ ok: true, text: `Popups đã chọn ${list.length} tài nguyên.` }) }}
        onClose={() => setPickerMode(null)}
      />
    </>
  )
}
