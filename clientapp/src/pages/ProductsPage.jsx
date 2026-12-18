import React, { useEffect, useMemo, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, buildProductSvgDataUrl, fmtMoney, mapAuditEntryForDrawer, MASTER_BRANDS, PIM_AUDIT_FIELD_LABELS } from '../api'
import {
  ApprovalStatusBadge,
  CompletenessBadge,
  Field,
  Flash,
  Pagination,
  ProductStatusBadge,
  ProductTypeBadge
} from '../components/UiKit'
import { useVinaPageExport, VinaAuditDiffDrawer } from '../vinacore-ui/index.js'

export default function ProductsPage() {
  const navigate = useNavigate()
  const [rows, setRows] = useState([])
  const [groups, setGroups] = useState([])
  const [loading, setLoading] = useState(false)
  const [msg, setMsg] = useState(null)

  // Filters
  const [q, setQ] = useState('')
  const [productGrpCode, setProductGrpCode] = useState('')
  const [ckbProduct, setCkbProduct] = useState(false)
  const [ckbService, setCkbService] = useState(false)
  const [ckbCombo, setCkbCombo] = useState(false)
  const [flagActive, setFlagActive] = useState('')
  const [approvalFilter, setApprovalFilter] = useState('')
  const [lstAttribute, setLstAttribute] = useState('')
  const [brandFilter, setBrandFilter] = useState('')

  // Selection & pagination
  const [selectedIds, setSelectedIds] = useState([])
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [auditState, setAuditState] = useState({ open: false, title: '', subtitle: '', entries: [] })

  const openSkuAuditDiff = async (prod) => {
    try {
      const r = await api.auditTrail({ entityId: prod.code || String(prod.id), page: 1, pageSize: 25 })
      setAuditState({
        open: true,
        title: `Audit Diff SKU: ${prod.productCodeUser || prod.code}`,
        subtitle: prod.name || '',
        entries: (r.data?.items || []).map(mapAuditEntryForDrawer).filter(Boolean)
      })
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const loadGroups = async () => {
    const r = await api.groups()
    setGroups(r.data || [])
  }

  const loadProducts = async () => {
    setLoading(true)
    try {
      const r = await api.products({
        q: q.trim(),
        productGrpCode,
        brandCode: brandFilter,
        flagActive,
        approvalStatus: approvalFilter,
        ckbproduct: ckbProduct ? '1' : '',
        ckbservices: ckbService ? '1' : '',
        ckbcombo: ckbCombo ? '1' : '',
        lstattribute: lstAttribute.trim()
      })
      setRows(r.data || [])
      setSelectedIds([])
      setPage(1)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setLoading(false)
    }
  }

  useEffect(() => {
    loadGroups()
    loadProducts()
  }, [])

  useVinaPageExport({
    title: 'Danh mục Hàng hóa',
    onExportExcel: () => api.exportTableExcel({
      title: 'Danh mục Hàng hóa & BOM',
      subtitle: `Tổng SKU đang hiển thị: ${rows.length}`,
      fileName: 'MiniPIM-Products.xlsx',
      headers: ['Mã SKU', 'Mã NB', 'Tên hàng hóa', 'Loại', 'Nhóm', 'Hãng', 'ĐVT', 'VAT', 'Giá mua', 'Giá bán', 'Hoàn thiện %', 'Phê duyệt', 'Trạng thái'],
      rows: rows.map(p => [
        p.code, p.productCodeUser || p.code, p.name, p.productType || 'PRODUCT',
        p.group || p.productGrpCode || '—', p.brandCode || '—', p.uom || 'cái', p.vatRateCode || 'VAT10',
        p.costPrice ?? 0, p.salePrice ?? 0, `${p.completenessScore ?? 0}%`, p.approvalStatus || 'Draft',
        p.flagActive === '1' ? 'Đang bán' : 'Ngừng bán'
      ])
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'DANH MỤC HÀNG HÓA & ĐỊNH MỨC BOM',
      subtitle: `Tổng SKU theo bộ lọc: ${rows.length}`,
      fileName: 'MiniPIM-Products.pdf',
      headers: ['Mã SKU', 'Tên hàng hóa', 'Loại', 'ĐVT', 'Giá mua', 'Giá bán', 'Duyệt', 'Hoàn thiện'],
      rows: rows.map(p => [
        p.code, p.name, p.productType || 'PRODUCT', p.uom || 'cái',
        fmtMoney(p.costPrice), fmtMoney(p.salePrice), p.approvalStatus || 'Draft', `${p.completenessScore ?? 0}%`
      ])
    })
  }, [rows])

  const pagedRows = useMemo(() => {
    const start = (page - 1) * pageSize
    return rows.slice(start, start + pageSize)
  }, [rows, page, pageSize])

  const allOnPageSelected = pagedRows.length > 0 && pagedRows.every(r => selectedIds.includes(r.id))
  const toggleAllOnPage = () => {
    if (allOnPageSelected) {
      const pageSet = new Set(pagedRows.map(r => r.id))
      setSelectedIds(prev => prev.filter(id => !pageSet.has(id)))
    } else {
      setSelectedIds(prev => Array.from(new Set([...prev, ...pagedRows.map(r => r.id)])))
    }
  }
  const toggleRow = (id) => {
    setSelectedIds(prev => prev.includes(id) ? prev.filter(x => x !== id) : [...prev, id])
  }

  const runBulkAction = async (action) => {
    if (selectedIds.length === 0) {
      setMsg({ warn: true, text: 'Vui lòng tick chọn ít nhất 1 hàng hóa.' })
      return
    }
    try {
      let res
      if (action === 'stop') res = await api.stopProducts(selectedIds)
      else if (action === 'active') res = await api.activeProducts(selectedIds)
      else if (action === 'delete') res = await api.deleteProducts(selectedIds)
      setMsg({ ok: true, text: res.data?.message || `Đã thực hiện thành công (${selectedIds.length} bản ghi).` })
      await loadProducts()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Danh mục Hàng hóa (SKU)</h1>
          <div className="muted" style={{ fontSize: 12 }}>Quản trị thông tin sản phẩm, biến thể, ĐVT quy đổi, định mức BOM, ảnh DAM &amp; đồng bộ đa kênh</div>
        </div>
        <div className="sp" />
        <button className="btn ghost sm" onClick={() => runBulkAction('active')} disabled={selectedIds.length === 0}>Kích hoạt bán</button>
        <button className="btn warning sm" onClick={() => runBulkAction('stop')} disabled={selectedIds.length === 0}>Ngừng kinh doanh</button>
        <button className="btn danger sm" onClick={() => runBulkAction('delete')} disabled={selectedIds.length === 0}>Xóa ({selectedIds.length})</button>
        <button className="btn" onClick={() => navigate('/products/new')}>+ Tạo mới hàng hóa</button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="card">
        <div className="form-grid" style={{ marginBottom: 10 }}>
          <Field label="Từ khóa (Mã / Tên / Barcode)">
            <input
              placeholder="Nhập mã SKU, tên hàng, barcode…"
              value={q}
              onChange={e => setQ(e.target.value)}
              onKeyDown={e => e.key === 'Enter' && loadProducts()}
            />
          </Field>
          <Field label="Nhóm sản phẩm">
            <select value={productGrpCode} onChange={e => setProductGrpCode(e.target.value)}>
              <option value="">— Tất cả nhóm —</option>
              {groups.map(g => <option key={g.id} value={g.code}>{g.code} — {g.name}</option>)}
            </select>
          </Field>
          <Field label="Nhãn hiệu">
            <select value={brandFilter} onChange={e => setBrandFilter(e.target.value)}>
              <option value="">— Tất cả nhãn hiệu —</option>
              {MASTER_BRANDS.map(b => <option key={b.code} value={b.code}>{b.code} — {b.name}</option>)}
            </select>
          </Field>
          <Field label="Trạng thái">
            <select value={flagActive} onChange={e => setFlagActive(e.target.value)}>
              <option value="">— Tất cả —</option>
              <option value="1">Đang kinh doanh</option>
              <option value="0">Ngừng kinh doanh</option>
            </select>
          </Field>
          <Field label="Phê duyệt (Workflow)">
            <select value={approvalFilter} onChange={e => setApprovalFilter(e.target.value)}>
              <option value="">— Tất cả —</option>
              <option value="Draft">Nháp (Draft)</option>
              <option value="Review">Chờ duyệt (Review)</option>
              <option value="Published">Đã phát hành (Published)</option>
              <option value="Archived">Lưu trữ (Archived)</option>
            </select>
          </Field>
          <Field label="Thuộc tính (VD: Ceramic, 12V)">
            <input placeholder="Lọc theo thuộc tính…" value={lstAttribute} onChange={e => setLstAttribute(e.target.value)} />
          </Field>
        </div>

        <div className="toolbar" style={{ marginBottom: 0 }}>
          <span className="muted" style={{ fontSize: 12.5, fontWeight: 600 }}>Loại hàng:</span>
          <label className={`check-chip ${ckbProduct ? 'on' : ''}`}>
            <input type="checkbox" checked={ckbProduct} onChange={e => setCkbProduct(e.target.checked)} /> Hàng hóa (PRODUCT)
          </label>
          <label className={`check-chip ${ckbService ? 'on' : ''}`}>
            <input type="checkbox" checked={ckbService} onChange={e => setCkbService(e.target.checked)} /> Dịch vụ (SERVICE)
          </label>
          <label className={`check-chip ${ckbCombo ? 'on' : ''}`}>
            <input type="checkbox" checked={ckbCombo} onChange={e => setCkbCombo(e.target.checked)} /> Combo (COMBO)
          </label>
          <div className="sp" />
          <button className="btn ghost sm" onClick={() => {
            setQ(''); setProductGrpCode(''); setBrandFilter(''); setFlagActive(''); setApprovalFilter(''); setLstAttribute('')
            setCkbProduct(false); setCkbService(false); setCkbCombo(false)
          }}>Đặt lại</button>
          <button className="btn sm" onClick={loadProducts}>Tìm kiếm</button>
        </div>
      </div>

      <div className="card" style={{ padding: 0, overflow: 'hidden' }} data-no-row-detail="true">
        <div className="table-wrap">
          <table data-no-row-detail="true" style={{ fontSize: 12.5 }}>
            <thead>
              <tr>
                <th style={{ width: 32 }}><input type="checkbox" checked={allOnPageSelected} onChange={toggleAllOnPage} /></th>
                <th style={{ width: 48 }}>Ảnh</th>
                <th>Mã hàng (SKU)</th>
                <th>Tên hàng hóa</th>
                <th>Loại / Nhóm</th>
                <th>Nhãn hiệu</th>
                <th>ĐVT</th>
                <th className="right">Giá mua / bán</th>
                <th>Phê duyệt</th>
                <th>Trạng thái</th>
                <th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {loading && <tr><td colSpan={11} className="muted center" style={{ padding: 24 }}>Đang tải danh sách hàng hóa…</td></tr>}
              {!loading && pagedRows.map(p => (
                <tr
                  key={p.id}
                  className="tr-click"
                  onClick={() => navigate(`/products/${p.id}`)}
                  onDoubleClick={() => navigate(`/products/${p.id}`)}
                  title="Nhấp để mở không gian chi tiết sản phẩm toàn trang"
                >
                  <td onClick={e => e.stopPropagation()}><input type="checkbox" checked={selectedIds.includes(p.id)} onChange={() => toggleRow(p.id)} /></td>
                  <td>
                    <img
                      src={p.imageUrl || buildProductSvgDataUrl(p.productCodeUser || p.code, p.name)}
                      alt={p.name || p.code}
                      style={{ width: 48, height: 34, objectFit: 'cover', borderRadius: 6, border: '1px solid var(--border)', display: 'block', background: '#f8fafc' }}
                      onError={e => {
                        const fallback = buildProductSvgDataUrl(p.productCodeUser || p.code, p.name)
                        if (e.currentTarget.src !== fallback) e.currentTarget.src = fallback
                      }}
                    />
                  </td>
                  <td className="mono">
                    <span style={{ fontWeight: 700, color: 'var(--brand)' }}>{p.productCodeUser || p.code}</span>
                    {p.barcode && <div className="muted" style={{ fontSize: 11 }}>{p.barcode}</div>}
                  </td>
                  <td>
                    <div style={{ fontWeight: 600 }}>{p.name}</div>
                    {p.productNameEn && <div className="muted" style={{ fontSize: 11.5 }}>{p.productNameEn}</div>}
                  </td>
                  <td>
                    <ProductTypeBadge type={p.productType} />
                    {p.group && <div style={{ marginTop: 2 }}><span className="pill">{p.group}</span></div>}
                  </td>
                  <td>{p.brandName || p.brandCode || '—'}</td>
                  <td>{p.uom} ({p.countPrdBase || 1})</td>
                  <td className="right">
                    <div className="muted" style={{ fontSize: 11 }}>{fmtMoney(p.costPrice)}</div>
                    <div style={{ fontWeight: 600 }}>{fmtMoney(p.salePrice)}</div>
                  </td>
                  <td>
                    <ApprovalStatusBadge status={p.approvalStatus} />
                    <div style={{ marginTop: 2 }}><CompletenessBadge score={p.completenessScore} /></div>
                  </td>
                  <td><ProductStatusBadge status={p.status} /></td>
                  <td className="right" onClick={e => e.stopPropagation()}>
                    <div style={{ display: 'flex', gap: 4, flexWrap: 'wrap', justifyContent: 'flex-end' }}>
                      <button type="button" className="btn ghost xs" onClick={() => openSkuAuditDiff(p)}>Audit Diff</button>
                      <button className="btn ghost xs" onClick={() => navigate(`/products/${p.id}`)}>Chi tiết</button>
                    </div>
                  </td>
                </tr>
              ))}
              {!loading && pagedRows.length === 0 && (
                <tr><td colSpan={11} className="muted center" style={{ padding: 28 }}>Không tìm thấy hàng hóa phù hợp.</td></tr>
              )}
            </tbody>
          </table>
        </div>
        <Pagination
          total={rows.length}
          page={page}
          pageSize={pageSize}
          onPageChange={setPage}
          onPageSizeChange={s => { setPageSize(s); setPage(1) }}
        />
      </div>

      <VinaAuditDiffDrawer
        open={auditState.open}
        onClose={() => setAuditState(s => ({ ...s, open: false }))}
        title={auditState.title}
        subtitle={auditState.subtitle}
        entries={auditState.entries}
        fieldLabels={PIM_AUDIT_FIELD_LABELS}
      />
    </>
  )
}
