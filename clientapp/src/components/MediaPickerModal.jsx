/**
 * MediaPickerModal.jsx — Cửa sổ chọn tệp &amp; hình ảnh từ kho CKFinder Media Repository.
 * Port 1:1 từ Content/plugin/ckfinder/_samples/aspx/popup.aspx (chọn đơn) &amp; popups.aspx (chọn nhiều tệp).
 */
import React, { useEffect, useState } from 'react'
import { api } from '../api'
import { Modal } from './UiKit'
import { Icon } from './EnterprisePrimitives'

/**
 * Modal chọn tài nguyên Media cho Sản phẩm / Khách hàng.
 * @param {{ open: boolean, multi?: boolean, resourceType?: 'Images'|'Files'|'', title?: string, onPick?: (asset: any)=>void, onPickMany?: (assets: any[])=>void, onClose: ()=>void }} props
 */
export default function MediaPickerModal({
  open,
  multi = false,
  resourceType = '',
  title,
  onPick,
  onPickMany,
  onClose
}) {
  const [rType, setRType] = useState(resourceType || 'Images')
  const [q, setQ] = useState('')
  const [items, setItems] = useState([])
  const [loading, setLoading] = useState(false)
  const [selectedIds, setSelectedIds] = useState([])
  const [err, setErr] = useState('')

  const load = async (rt = rType, kw = q) => {
    setLoading(true)
    setErr('')
    try {
      const r = await api.mediaList({ resourceType: rt, q: kw.trim(), includeFolders: false })
      setItems(r.data?.items || [])
    } catch (e) {
      setErr(e.message)
    } finally {
      setLoading(false)
    }
  }

  useEffect(() => {
    if (!open) return
    const nextType = resourceType || 'Images'
    setRType(nextType)
    setSelectedIds([])
    load(nextType, '')
  }, [open, resourceType])

  if (!open) return null

  const toggleSelect = (id) => {
    setSelectedIds(prev => prev.includes(id) ? prev.filter(x => x !== id) : [...prev, id])
  }

  const handleUpload = async (e) => {
    const file = e.target.files?.[0]
    if (!file) return
    setErr('')
    try {
      await api.uploadMediaFile(file, rType, '/', `Tải lên từ ${multi ? 'popups.aspx' : 'popup.aspx'}`)
      await load(rType, q)
    } catch (ex) {
      setErr(ex.message)
    } finally {
      e.target.value = ''
    }
  }

  const applyMulti = () => {
    const chosen = items.filter(x => selectedIds.includes(x.id))
    onPickMany && onPickMany(chosen)
  }

  return (
    <Modal
      title={title || (multi ? 'Chọn nhiều tài nguyên Media (port 1:1 popups.aspx)' : 'Chọn tài nguyên Media (port 1:1 popup.aspx)')}
      onClose={onClose}
      wide
      top
      footer={
        multi ? (
          <>
            <span className="muted" style={{ marginRight: 'auto' }}>Đã chọn {selectedIds.length} tệp</span>
            <button type="button" className="btn gray" onClick={onClose}>Hủy</button>
            <button type="button" className="btn" disabled={selectedIds.length === 0} onClick={applyMulti}>Áp dụng ({selectedIds.length})</button>
          </>
        ) : (
          <button type="button" className="btn gray" onClick={onClose}>Đóng</button>
        )
      }
    >
      <div className="toolbar">
        <select style={{ maxWidth: 150 }} value={rType} onChange={e => { setRType(e.target.value); load(e.target.value, q) }}>
          <option value="Images">Images (Ảnh)</option>
          <option value="Files">Files (Tài liệu)</option>
        </select>
        <input
          style={{ flex: 1 }}
          placeholder="Tìm theo tên tệp hoặc mô tả…"
          value={q}
          onChange={e => setQ(e.target.value)}
          onKeyDown={e => e.key === 'Enter' && load(rType, q)}
        />
        <button type="button" className="btn ghost sm" onClick={() => load(rType, q)}>Tìm</button>
        <label className="btn sm" style={{ margin: 0, cursor: 'pointer' }}>
          <Icon name="plus" size={14} /> Tải tệp lên
          <input type="file" style={{ display: 'none' }} onChange={handleUpload} />
        </label>
      </div>

      {err && <div className="flash err">{err}</div>}
      {loading && <p className="muted center">Đang tải danh sách tài nguyên…</p>}

      {!loading && (
        <div className="media-grid" style={{ maxHeight: 400, overflowY: 'auto', padding: 2 }}>
          {items.map(it => {
            const isSel = selectedIds.includes(it.id)
            const isImg = it.resourceType === 'Images' || ['png', 'jpg', 'jpeg', 'gif', 'webp', 'svg', 'bmp'].includes(it.extension)
            return (
              <div
                key={it.id}
                className={`media-card${isSel ? ' selected' : ''}`}
                onClick={() => multi ? toggleSelect(it.id) : (onPick && onPick(it))}
              >
                <div className="media-thumb">
                  {isImg ? (
                    <img src={it.urlPath} alt={it.fileName} />
                  ) : (
                    <div style={{ textAlign: 'center', color: 'var(--brand)' }}>
                      <Icon name="file" size={28} />
                      <div className="mono" style={{ fontSize: 11, marginTop: 4 }}>.{it.extension}</div>
                    </div>
                  )}
                </div>
                <div style={{ padding: '8px 10px' }}>
                  <div className="mono" style={{ fontSize: 12, fontWeight: 700, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }} title={it.fileName}>
                    {it.fileName}
                  </div>
                  <div className="muted" style={{ fontSize: 11 }}>{it.folderPath} · {(it.sizeBytes / 1024).toFixed(1)} KB</div>
                </div>
              </div>
            )
          })}
          {items.length === 0 && <div className="muted center" style={{ gridColumn: '1 / -1', padding: 24 }}>Không có tệp phù hợp trong nhóm {rType}.</div>}
        </div>
      )}
    </Modal>
  )
}
