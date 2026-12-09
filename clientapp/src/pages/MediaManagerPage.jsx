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
import { useVinaPageExport } from '../vinacore-ui/index.js'

/**
 * Trang Quản lý Tài nguyên Media &amp; CKFinder Connector.
 */
export default function MediaManagerPage() {
  const [tab, setTab] = useState('standalone') // standalone | popups | connector
  const [msg, setMsg] = useState(null)

  const [resourceType, setResourceType] = useState('Images')
  const [folderPath, setFolderPath] = useState('/')
  const [q, setQ] = useState('')
  const [tagFilter, setTagFilter] = useState('')
  const [catFilter, setCatFilter] = useState('')
  const [allAssets, setAllAssets] = useState([])
  const [damStats, setDamStats] = useState(null)
  const [selectedAsset, setSelectedAsset] = useState(null)

  // Modals
  const [newFolderOpen, setNewFolderOpen] = useState(false)
  const [newFolderName, setNewFolderName] = useState('')
  const [renameModal, setRenameModal] = useState(null)
  const [quickSvgOpen, setQuickSvgOpen] = useState(false)
  const [svgForm, setSvgForm] = useState({ fileName: 'mau-tem-nhan.svg', title: 'TEM PHỤ TÙNG OEM', description: 'Tài nguyên vector tạo nhanh', tags: 'hero,shopee,website', assetCategory: 'ProductHero', productCode: '', widthPx: 1000, heightPx: 1000 })

  // Popup / Popups Demo State
  const [pickerMode, setPickerMode] = useState(null) // 'single' | 'multi'
  const [pickedSingle, setPickedSingle] = useState(null)
  const [pickedMulti, setPickedMulti] = useState([])

  // Connector Console State
  const [connCmd, setConnCmd] = useState('Init')
  const [connResult, setConnResult] = useState(null)

  const loadAssets = async () => {
    try {
      const [r, st] = await Promise.all([
        api.mediaList({ resourceType, q: q.trim(), tag: tagFilter || undefined, assetCategory: catFilter || undefined }),
        api.damStats().catch(() => ({ data: null }))
      ])
      setAllAssets(r.data?.items || [])
      if (st?.data) setDamStats(st.data)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  useEffect(() => {
    loadAssets()
  }, [resourceType, tagFilter, catFilter])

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
      const w = Number(svgForm.widthPx) || 1000
      const h = Number(svgForm.heightPx) || 1000
      const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 360 220"><rect width="360" height="220" rx="14" fill="#059669"/><text x="180" y="106" text-anchor="middle" font-family="sans-serif" font-size="20" font-weight="800" fill="#ffffff">${svgForm.title}</text><text x="180" y="136" text-anchor="middle" font-family="monospace" font-size="12" fill="#d1fae5">${svgForm.fileName}</text></svg>`
      await api.uploadMediaJson({
        resourceType: 'Images',
        folderPath,
        fileName: svgForm.fileName.endsWith('.svg') ? svgForm.fileName : `${svgForm.fileName}.svg`,
        contentType: 'image/svg+xml',
        textContent: svg,
        description: svgForm.description,
        tags: svgForm.tags,
        assetCategory: svgForm.assetCategory,
        widthPx: w,
        heightPx: h,
        productCode: svgForm.productCode
      })
      setMsg({ ok: true, text: 'Đã tạo nhanh ảnh SVG chuẩn DAM trong kho Media!' })
      setQuickSvgOpen(false)
      await loadAssets()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const saveRename = async () => {
    if (!renameModal) return
    try {
      await api.updateMediaAsset(renameModal.id, {
        fileName: renameModal.fileName,
        description: renameModal.description,
        tags: renameModal.tags,
        assetCategory: renameModal.assetCategory,
        productCode: renameModal.productCode,
        widthPx: Number(renameModal.widthPx) || 0,
        heightPx: Number(renameModal.heightPx) || 0
      })
      setMsg({ ok: true, text: 'Đã cập nhật thông tin & thẻ DAM tài nguyên!' })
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

  const damFiles = useMemo(() => allAssets.filter(x => !x.isFolder), [allAssets])

  useVinaPageExport({
    title: 'Kho ảnh & Tài nguyên Số DAM (MiniPIM)',
    onExportExcel: () => api.exportTableExcel({
      title: 'Danh mục Tài nguyên DAM MiniPIM',
      fileName: 'MiniPIM-DAM-Assets.xlsx',
      headers: ['ID', 'Thư mục', 'Tên tệp', 'Nhóm DAM', 'SKU liên kết', 'Kích thước (px)', 'Tags', 'Dung lượng (KB)', 'SHA-256'],
      rows: damFiles.length > 0
        ? damFiles.map(a => [a.id, a.folderPath, a.fileName, a.assetCategory, a.productCode || '—', `${a.widthPx}x${a.heightPx}`, a.tags || '', (a.sizeBytes / 1024).toFixed(1), a.sha256Hash || ''])
        : [['—', folderPath, 'Chưa có tài nguyên', resourceType, '—', '—', '—', '0', '—']]
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'BÁO CÁO KHO TÀI NGUYÊN SỐ (DAM)',
      fileName: 'MiniPIM-DAM-Assets.pdf',
      headers: ['Tên tệp', 'Nhóm DAM', 'SKU', 'Kích thước', 'Tags'],
      rows: damFiles.length > 0
        ? damFiles.map(a => [a.fileName, a.assetCategory, a.productCode || '—', `${a.widthPx}x${a.heightPx}`, a.tags || '—'])
        : [['Chưa có tài nguyên', resourceType, '—', '—', '—']]
    })
  }, [damFiles, folderPath, resourceType])

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>DAM — Quản trị Tài nguyên Số &amp; Media Tagging</h1>
          <div className="muted">Gắn thẻ DAM Tags, kiểm chuẩn kích thước ảnh sàn Shopee/TikTok (≥800px), phát hiện trùng SHA-256 &amp; liên kết SKU</div>
        </div>
        <div className="sp" />
        <button className="btn ghost sm" onClick={() => setPickerMode('single')}>Chọn 1 tệp</button>
        <button className="btn ghost sm" onClick={() => setPickerMode('multi')}>Chọn nhiều tệp</button>
        <label className="btn sm" style={{ margin: 0, cursor: 'pointer' }}>
          <Icon name="plus" size={14} /> Tải tệp lên
          <input type="file" style={{ display: 'none' }} onChange={handleFileUpload} />
        </label>
      </div>

      {damStats && (
        <div className="kpi-grid">
          <div className="kpi">
            <div className="kpi-label">Tổng tài nguyên DAM</div>
            <div className="kpi-val">{damStats.totalAssets}</div>
            <div className="kpi-sub"><span>{damStats.totalImages} ảnh · {damStats.totalDocuments} tài liệu</span></div>
          </div>
          <div className="kpi">
            <div className="kpi-label">Đạt chuẩn ảnh Sàn (≥800px)</div>
            <div className="kpi-val" style={{ color: 'var(--ok)' }}>{damStats.channelReadyImages}</div>
            <div className="kpi-sub"><span>Shopee / TikTok / Website Ready</span></div>
          </div>
          <div className="kpi">
            <div className="kpi-label">Đã gắn Tag &amp; SKU</div>
            <div className="kpi-val">{damStats.taggedFiles}</div>
            <div className="kpi-sub"><span>Phủ ảnh SP: <b>{damStats.productImageCoveragePct}%</b></span></div>
          </div>
          <div className="kpi">
            <div className="kpi-label">Kiểm tra Trùng SHA-256</div>
            <div className="kpi-val" style={{ color: damStats.duplicateAssetsCount > 0 ? 'var(--warn)' : 'var(--ok)' }}>{damStats.duplicateAssetsCount}</div>
            <div className="kpi-sub"><span>{damStats.duplicateHashGroups} cụm trùng lặp</span></div>
          </div>
        </div>
      )}

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="tabs">
        <button className={`tab-btn ${tab === 'standalone' ? 'active' : ''}`} onClick={() => setTab('standalone')}>1. Trình quản lý tệp</button>
        <button className={`tab-btn ${tab === 'popups' ? 'active' : ''}`} onClick={() => setTab('popups')}>2. Bộ chọn đính kèm</button>
        <button className={`tab-btn ${tab === 'connector' ? 'active' : ''}`} onClick={() => { setTab('connector'); runConnector(connCmd) }}>3. Kiểm tra Kết nối Kho tệp</button>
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
                <div className="muted" style={{ fontWeight: 700, marginBottom: 6 }}>Thông tin DAM Asset</div>
                <div className="mono" style={{ fontSize: 11.5, wordBreak: 'break-all', marginBottom: 4 }}><b>URL:</b> {selectedAsset.urlPath}</div>
                <div className="muted" style={{ fontSize: 11.5 }}>Nhóm: <b>{selectedAsset.assetCategory || 'Gallery'}</b> · SKU: <b>{selectedAsset.productCode || '—'}</b></div>
                <div className="muted" style={{ fontSize: 11.5 }}>Kích thước: {selectedAsset.widthPx || '—'}×{selectedAsset.heightPx || '—'} px · {(selectedAsset.sizeBytes / 1024).toFixed(2)} KB</div>
                {selectedAsset.sha256Hash && <div className="mono muted" style={{ fontSize: 10.5, wordBreak: 'break-all' }}>SHA256: {selectedAsset.sha256Hash.slice(0, 16)}…</div>}
                <div className="muted" style={{ fontSize: 11.5 }}>Cập nhật: {fmtDateTime(selectedAsset.updatedAt)}</div>
              </div>
            )}
          </div>

          <div className="card">
            <div className="toolbar">
              <span className="pill mono">{resourceType}{folderPath}</span>
              <input style={{ maxWidth: 220 }} placeholder="Tìm tên, tag, SKU…" value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && loadAssets()} />
              <select style={{ maxWidth: 165 }} value={catFilter} onChange={e => setCatFilter(e.target.value)}>
                <option value="">— Tất cả nhóm DAM —</option>
                <option value="ProductHero">ProductHero</option>
                <option value="Gallery">Gallery</option>
                <option value="Datasheet">Datasheet</option>
                <option value="Manual">Manual</option>
                <option value="ChannelBanner">ChannelBanner</option>
              </select>
              <button className="btn ghost sm" onClick={loadAssets}>Lọc</button>
              <div className="sp" />
              {resourceType === 'Images' && (
                <button className="btn ghost sm" onClick={() => setQuickSvgOpen(true)}>+ Tạo mẫu ảnh SVG</button>
              )}
            </div>
            <div className="row" style={{ gap: 6, marginBottom: 12 }}>
              <span className="muted" style={{ fontSize: 11.5 }}>Lọc Tag nhanh:</span>
              {['', 'hero', 'shopee', 'tiktok', 'website', 'datasheet'].map(tg => (
                <button key={tg || 'all'} type="button" className={`btn xs ${tagFilter === tg ? '' : 'ghost'}`} onClick={() => setTagFilter(tg)}>
                  {tg ? `#${tg}` : 'Tất cả'}
                </button>
              ))}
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
                      <div className="muted" style={{ fontSize: 11 }}>
                        {(f.sizeBytes / 1024).toFixed(1)} KB · {f.widthPx > 0 ? `${f.widthPx}×${f.heightPx}px` : f.assetCategory}
                      </div>
                      <div style={{ display: 'flex', gap: 4, flexWrap: 'wrap' }}>
                        {f.productCode && <span className="badge primary" style={{ fontSize: 10 }}>{f.productCode}</span>}
                        {f.isDuplicate && <span className="badge warning" style={{ fontSize: 10 }}>Trùng SHA256</span>}
                        {(f.tags || '').split(',').filter(Boolean).slice(0, 2).map(t => (
                          <span key={t} className="pill" style={{ fontSize: 10 }}>#{t}</span>
                        ))}
                      </div>
                      <div style={{ display: 'flex', gap: 4, marginTop: 'auto', paddingTop: 6 }}>
                        <a className="btn xs ghost" href={f.urlPath} target="_blank" rel="noreferrer" onClick={e => e.stopPropagation()}>Mở</a>
                        <button type="button" className="btn xs gray" onClick={e => { e.stopPropagation(); setRenameModal({ id: f.id, fileName: f.fileName, description: f.description || '', tags: f.tags || '', assetCategory: f.assetCategory || 'Gallery', productCode: f.productCode || '', widthPx: f.widthPx || 0, heightPx: f.heightPx || 0 }) }}>Tag / Sửa</button>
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
            <h2 style={{ marginTop: 0 }}>Bộ chọn ảnh đại diện (1 tệp)</h2>
            <p className="muted">Dùng khi chọn 1 ảnh đại diện cho Hàng hóa hoặc Ảnh đại diện Khách hàng.</p>
            <button className="btn" onClick={() => setPickerMode('single')}>Mở bộ chọn (1 ảnh)</button>
            {pickedSingle && (
              <div style={{ marginTop: 14, padding: 12, borderRadius: 10, background: 'var(--brand-soft)', border: '1px solid var(--brand-border)' }}>
                <div><b>Tệp đã chọn:</b> <span className="mono">{pickedSingle.fileName}</span></div>
                <div className="mono" style={{ fontSize: 12, marginTop: 4 }}>{pickedSingle.urlPath}</div>
              </div>
            )}
          </div>

          <div className="card">
            <h2 style={{ marginTop: 0 }}>Bộ chọn đính kèm (Nhiều tệp)</h2>
            <p className="muted">Dùng khi đính kèm nhiều ảnh sản phẩm (tối đa 5 ảnh) hoặc nhiều tài liệu kỹ thuật.</p>
            <button className="btn" onClick={() => setPickerMode('multi')}>Mở bộ chọn (nhiều tệp)</button>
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
            <h2 style={{ margin: 0 }}>Kiểm tra Dịch vụ Kết nối Kho Media</h2>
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
            <Field label="Nhóm DAM"><select value={svgForm.assetCategory} onChange={e => setSvgForm({ ...svgForm, assetCategory: e.target.value })}><option value="ProductHero">ProductHero</option><option value="Gallery">Gallery</option><option value="ChannelBanner">ChannelBanner</option></select></Field>
            <Field label="SKU liên kết"><input value={svgForm.productCode} onChange={e => setSvgForm({ ...svgForm, productCode: e.target.value })} placeholder="VD: PT-LOC-DAU" /></Field>
            <Field label="DAM Tags (cách dấu phẩy)"><input value={svgForm.tags} onChange={e => setSvgForm({ ...svgForm, tags: e.target.value })} /></Field>
            <Field label="Mô tả"><input value={svgForm.description} onChange={e => setSvgForm({ ...svgForm, description: e.target.value })} /></Field>
          </div>
        </Modal>
      )}

      {renameModal && (
        <Modal
          title="Cập nhật Thông tin &amp; Thẻ DAM Asset"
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
            <Field label="Nhóm DAM"><select value={renameModal.assetCategory} onChange={e => setRenameModal({ ...renameModal, assetCategory: e.target.value })}><option value="ProductHero">ProductHero</option><option value="Gallery">Gallery</option><option value="Datasheet">Datasheet</option><option value="Manual">Manual</option><option value="ChannelBanner">ChannelBanner</option></select></Field>
            <Field label="DAM Tags (cách dấu phẩy)"><input value={renameModal.tags} onChange={e => setRenameModal({ ...renameModal, tags: e.target.value })} placeholder="hero,shopee,tiktok,website" /></Field>
            <Field label="Mã SKU liên kết"><input value={renameModal.productCode} onChange={e => setRenameModal({ ...renameModal, productCode: e.target.value })} placeholder="VD: PT-LOC-DAU" /></Field>
            <Field label="Rộng (px)"><input type="number" value={renameModal.widthPx} onChange={e => setRenameModal({ ...renameModal, widthPx: e.target.value })} /></Field>
            <Field label="Cao (px)"><input type="number" value={renameModal.heightPx} onChange={e => setRenameModal({ ...renameModal, heightPx: e.target.value })} /></Field>
            <Field label="Mô tả" span={2}><input value={renameModal.description} onChange={e => setRenameModal({ ...renameModal, description: e.target.value })} /></Field>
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
