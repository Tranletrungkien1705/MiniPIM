import React, { useEffect, useMemo, useState } from 'react'
import { api, fmtMoney, fmtDateTime, MASTER_BRANDS, MASTER_UOMS, MASTER_VAT_RATES, parseJsonSafe } from '../api'
import {
  ApprovalStatusBadge, CompletenessBadge, DetailDrawer, Field, Flash, Modal, Pagination, PopupPickerModal, ProductStatusBadge, ProductTypeBadge, StatusBadge
} from '../components/UiKit'
import MediaPickerModal from '../components/MediaPickerModal'
import { useVinaPageExport, VinaAvatar, VinaImageUploader } from '../vinacore-ui/index.js'

const EMPTY_PRODUCT = () => ({
  id: 0,
  code: '',
  productCodeUser: '',
  productType: 'PRODUCT',
  productLevelSys: 'ROOTPRD',
  productCodeBase: '',
  productCodeRoot: '',
  productCodeNetwork: '',
  name: '',
  productNameEn: '',
  groupId: '',
  productGrpCode: '',
  group: '',
  brandCode: '',
  brandName: '',
  uom: 'cái',
  valConvert: 1,
  barcode: '',
  vatRateCode: 'VAT10',
  gtin: '',
  ssccType: '',
  costPrice: 0,
  salePrice: 0,
  flagSell: '1',
  flagBuy: '1',
  qtyMinSt: 0,
  qtyEffSt: 0,
  qtyMaxSt: 0,
  flagSerial: '0',
  flagLot: '0',
  flagFg: '0',
  productStd: '',
  productExpiry: '',
  productQuyCach: '',
  productMnfUrl: '',
  productIntro: '',
  productUserGuide: '',
  productDrawing: '',
  productOrigin: '',
  imageUrl: '',
  productImagePathList: '[]',
  productFilePathList: '[]',
  listOfPrdDynamicFieldValue: '{}',
  description: '',
  flagActive: '1',
  status: 0,
  approvalStatus: 'Draft',
  weightGram: 0,
  lengthCm: 0,
  widthCm: 0,
  heightCm: 0,
  customField1: '',
  customField2: '',
  customField3: '',
  customField4: '',
  customField5: '',
  attributes: [],
  bom: [],
  units: []
})

export default function ProductsPage() {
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

  // Modal & Quick Detail Drawer state
  const [editingId, setEditingId] = useState(null) // null = closed, 0 = new, >0 = edit
  const [detailProd, setDetailProd] = useState(null)
  const [detailPrices, setDetailPrices] = useState([])
  const [detailLoading, setDetailLoading] = useState(false)
  const [customFields, setCustomFields] = useState([])
  const [wfActor, setWfActor] = useState('checker.mgr')
  const [wfNote, setWfNote] = useState('')
  const [varColors, setVarColors] = useState('Đen, Bạc')
  const [varSizes, setVarSizes] = useState('Tiêu chuẩn, Pro')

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
    api.productCustomFields().then(r => setCustomFields(r.data || [])).catch(() => {})
  }, [])

  useVinaPageExport({
    title: 'Danh mục Hàng hóa (Mst_Product)',
    onExportExcel: () => api.exportTableExcel({
      title: 'Danh mục Hàng hóa & BOM (Mst_Product)',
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
      title: 'DANH MỤC HÀNG HÓA & ĐỊNH MỨC BOM (Mst_Product)',
      subtitle: `Tổng SKU theo bộ lọc: ${rows.length}`,
      fileName: 'MiniPIM-Products.pdf',
      headers: ['Mã SKU', 'Tên hàng hóa', 'Loại', 'ĐVT', 'Giá mua', 'Giá bán', 'Duyệt', 'Hoàn thiện'],
      rows: rows.map(p => [
        p.code, p.name, p.productType || 'PRODUCT', p.uom || 'cái',
        fmtMoney(p.costPrice), fmtMoney(p.salePrice), p.approvalStatus || 'Draft', `${p.completenessScore ?? 0}%`
      ])
    })
  }, [rows])

  const customFieldMap = useMemo(() => {
    const m = {
      CustomField1: 'Mã OEM / Part Number',
      CustomField2: 'Dòng xe tương thích',
      CustomField3: 'Nhà máy / Xuất xứ lô',
      CustomField4: 'Chính sách bảo hành',
      CustomField5: 'Quy cách đóng gói chuẩn'
    }
    ;(customFields || []).forEach(cf => {
      if (cf.productCustomFieldCode && cf.productCustomFieldName) {
        m[cf.productCustomFieldCode] = cf.productCustomFieldName
      }
    })
    return m
  }, [customFields])

  const openQuickDetail = async (row) => {
    setDetailProd(row)
    setDetailPrices([])
    setDetailLoading(true)
    try {
      const [pRes, spRes] = await Promise.all([
        api.product(row.id),
        api.specPrices({ specCode: row.code })
      ])
      if (pRes.data) setDetailProd(pRes.data)
      setDetailPrices(spRes.data?.items || [])
    } catch { /* fallback to row */ }
    finally { setDetailLoading(false) }
  }

  const pagedRows = useMemo(() => {
    const start = (page - 1) * pageSize
    return rows.slice(start, start + pageSize)
  }, [rows, page, pageSize])

  const runWorkflow = async (prodId, targetStatus) => {
    try {
      const r = await api.workflowProduct(prodId, { targetStatus, actor: wfActor, note: wfNote })
      setMsg({ ok: true, text: `Đã chuyển trạng thái phê duyệt sang ${targetStatus}!` })
      if (r.data?.product) setDetailProd(r.data.product)
      setWfNote('')
      await loadProducts()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const generateVariants = async (prodId) => {
    const colors = varColors.split(',').map(s => s.trim()).filter(Boolean)
    const sizes = varSizes.split(',').map(s => s.trim()).filter(Boolean)
    try {
      const r = await api.generateVariants(prodId, { colors, sizes, defaultStockQty: 20 })
      setMsg({ ok: true, text: `Đã sinh ${r.data?.added ?? 0} biến thể mới (Tổng ${r.data?.total ?? 0} biến thể).` })
      const pRes = await api.product(prodId)
      if (pRes.data) setDetailProd(pRes.data)
      await loadProducts()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const deleteVariantRow = async (prodId, variantId) => {
    try {
      await api.deleteVariant(variantId)
      const pRes = await api.product(prodId)
      if (pRes.data) setDetailProd(pRes.data)
      await loadProducts()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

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
          <div className="muted" style={{ fontSize: 12 }}>Quản trị thông tin sản phẩm, đơn vị tính quy đổi, định mức BOM, bảng giá và thông số kỹ thuật</div>
        </div>
        <div className="sp" />
        <button className="btn ghost sm" onClick={() => runBulkAction('active')} disabled={selectedIds.length === 0}>Kích hoạt bán</button>
        <button className="btn warning sm" onClick={() => runBulkAction('stop')} disabled={selectedIds.length === 0}>Ngừng kinh doanh</button>
        <button className="btn danger sm" onClick={() => runBulkAction('delete')} disabled={selectedIds.length === 0}>Xóa ({selectedIds.length})</button>
        <button className="btn" onClick={() => setEditingId(0)}>+ Tạo mới hàng hóa</button>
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
            setQ(''); setProductGrpCode(''); setBrandFilter(''); setFlagActive(''); setApprovalFilter(''); setLstAttribute('');
            setCkbProduct(false); setCkbService(false); setCkbCombo(false);
          }}>Đặt lại</button>
          <button className="btn sm" onClick={loadProducts}>Tìm kiếm</button>
        </div>
      </div>

      <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th style={{ width: 36 }}><input type="checkbox" checked={allOnPageSelected} onChange={toggleAllOnPage} /></th>
                <th style={{ width: 56 }}>Ảnh</th>
                <th>Mã hàng (SKU)</th>
                <th>Tên hàng hóa</th>
                <th>Loại / Cấp</th>
                <th>Nhóm</th>
                <th>Nhãn hiệu</th>
                <th>ĐVT</th>
                <th className="right">Giá mua</th>
                <th className="right">Giá bán</th>
                <th>SL ĐVT</th>
                <th>Phê duyệt</th>
                <th>Độ đủ</th>
                <th>Trạng thái</th>
                <th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {loading && <tr><td colSpan={15} className="muted center" style={{ padding: 24 }}>Đang tải danh sách hàng hóa…</td></tr>}
              {!loading && pagedRows.map(p => (
                <tr key={p.id} className="tr-click" onClick={() => openQuickDetail(p)}>
                  <td onClick={e => e.stopPropagation()}><input type="checkbox" checked={selectedIds.includes(p.id)} onChange={() => toggleRow(p.id)} /></td>
                  <td><VinaAvatar src={p.imageUrl} name={p.name} size={40} shape="rounded" /></td>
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
                    <div className="muted" style={{ fontSize: 11, marginTop: 2 }}>{p.productLevelSys}</div>
                  </td>
                  <td>{p.group ? <span className="pill">{p.group}</span> : '—'}</td>
                  <td>{p.brandName || p.brandCode || '—'}</td>
                  <td>{p.uom}</td>
                  <td className="right">{fmtMoney(p.costPrice)}</td>
                  <td className="right" style={{ fontWeight: 600 }}>{fmtMoney(p.salePrice)}</td>
                  <td className="center"><span className="pill">{p.countPrdBase || 1}</span></td>
                  <td><ApprovalStatusBadge status={p.approvalStatus} /></td>
                  <td><CompletenessBadge score={p.completenessScore} /></td>
                  <td><ProductStatusBadge status={p.status} /></td>
                  <td className="right" onClick={e => e.stopPropagation()}>
                    <button className="btn ghost sm" onClick={() => setEditingId(p.id)}>Sửa</button>
                  </td>
                </tr>
              ))}
              {!loading && pagedRows.length === 0 && (
                <tr><td colSpan={15} className="muted center" style={{ padding: 28 }}>Không tìm thấy hàng hóa phù hợp.</td></tr>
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

      <DetailDrawer
        open={!!detailProd}
        wide
        title={detailProd ? `${detailProd.productCodeUser || detailProd.code} — ${detailProd.name}` : ''}
        subtitle={detailProd ? [detailProd.productNameEn, detailProd.group, detailProd.brandName || detailProd.brandCode].filter(Boolean).join(' · ') : ''}
        badges={detailProd && (
          <>
            <ProductTypeBadge type={detailProd.productType} />
            <ApprovalStatusBadge status={detailProd.approvalStatus} />
            <CompletenessBadge score={detailProd.completeness?.score ?? detailProd.completenessScore ?? 0} />
            <ProductStatusBadge status={detailProd.status} />
          </>
        )}
        onClose={() => setDetailProd(null)}
        footer={detailProd && (
          <>
            <button className="btn gray" onClick={() => setDetailProd(null)}>Đóng</button>
            <button
              className="btn ghost"
              onClick={async () => {
                try { await api.exportProductSpecPdf(detailProd.id) } catch (e) { setMsg({ ok: false, text: e.message }) }
              }}
            >
              In / Tải PDF Thông số &amp; BOM
            </button>
            <button className="btn" onClick={() => { const id = detailProd.id; setDetailProd(null); setEditingId(id) }}>
              Chỉnh sửa sản phẩm
            </button>
          </>
        )}
      >
        {detailProd && (
          <>
            {detailLoading && <p className="muted">Đang đồng bộ thông tin chi tiết, BOM &amp; bảng giá…</p>}

            <div className="dl">
              <div className="dl-item"><span className="k">Mã SKU hệ thống</span><span className="v mono">{detailProd.code}</span></div>
              <div className="dl-item"><span className="k">Barcode / GTIN</span><span className="v mono">{detailProd.barcode || detailProd.gtin || '—'}</span></div>
              <div className="dl-item"><span className="k">Đơn vị tính gốc</span><span className="v">{detailProd.uom}</span></div>
              <div className="dl-item"><span className="k">Thuế suất VAT</span><span className="v">{detailProd.vatRateCode || 'VAT10'}</span></div>
              <div className="dl-item"><span className="k">Giá nhập / vốn</span><span className="v tnum">{fmtMoney(detailProd.costPrice)}</span></div>
              <div className="dl-item"><span className="k">Giá bán niêm yết</span><span className="v tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(detailProd.salePrice)}</span></div>
              <div className="dl-item"><span className="k">Định mức tồn kho (Min/Eff/Max)</span><span className="v tnum">{detailProd.qtyMinSt ?? 0} / {detailProd.qtyEffSt ?? 0} / {detailProd.qtyMaxSt ?? 0}</span></div>
              <div className="dl-item"><span className="k">Quản lý kho</span><span className="v">{detailProd.flagSerial === '1' ? 'Theo Serial' : detailProd.flagLot === '1' ? 'Theo Lô (LOT)' : 'Hàng thường'}</span></div>
              <div className="dl-item"><span className="k">Logistics (Trọng lượng / L×W×H)</span><span className="v tnum">{detailProd.weightGram ?? 0} g · {detailProd.lengthCm ?? 0}×{detailProd.widthCm ?? 0}×{detailProd.heightCm ?? 0} cm</span></div>
              <div className="dl-item"><span className="k">Maker / Checker</span><span className="v">{detailProd.submittedBy || '—'} → {detailProd.reviewedBy || '—'}</span></div>
            </div>

            <div className="section-h">Quy trình Phê duyệt Vòng đời SKU (Maker-Checker)</div>
            <div className="card" style={{ background: 'var(--surface-subtle)', padding: 12, marginBottom: 14 }}>
              <div className="form-grid-2" style={{ marginBottom: 8 }}>
                <Field label="Người thao tác (Actor)">
                  <input value={wfActor} onChange={e => setWfActor(e.target.value)} placeholder="VD: content.staff / checker.mgr" />
                </Field>
                <Field label="Ghi chú duyệt / lý do">
                  <input value={wfNote} onChange={e => setWfNote(e.target.value)} placeholder="Ghi chú chuyển trạng thái…" />
                </Field>
              </div>
              <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                {detailProd.approvalStatus === 'Draft' && (
                  <button type="button" className="btn sm" onClick={() => runWorkflow(detailProd.id, 'Review')}>Trình duyệt (Review)</button>
                )}
                {detailProd.approvalStatus === 'Review' && (
                  <>
                    <button type="button" className="btn sm" onClick={() => runWorkflow(detailProd.id, 'Published')}>Phê duyệt &amp; Phát hành (Published)</button>
                    <button type="button" className="btn warning sm" onClick={() => runWorkflow(detailProd.id, 'Draft')}>Trả về Nháp (Draft)</button>
                  </>
                )}
                {detailProd.approvalStatus === 'Published' && (
                  <button type="button" className="btn gray sm" onClick={() => runWorkflow(detailProd.id, 'Archived')}>Lưu trữ (Archived)</button>
                )}
                {detailProd.approvalStatus === 'Archived' && (
                  <button type="button" className="btn ghost sm" onClick={() => runWorkflow(detailProd.id, 'Draft')}>Mở lại bản Nháp</button>
                )}
                {detailProd.approvalNote && <span className="muted" style={{ fontSize: 12, alignSelf: 'center' }}>Ghi chú gần nhất: {detailProd.approvalNote}</span>}
              </div>
            </div>

            <div className="section-h">Ma trận Biến thể (Màu sắc × Kích thước) — {(detailProd.variants || []).length} biến thể</div>
            <div className="card" style={{ background: 'var(--surface-subtle)', padding: 12, marginBottom: 14 }}>
              <div className="form-grid-3" style={{ marginBottom: 8 }}>
                <Field label="Trục 1 (Màu sắc, cách dấu phẩy)"><input value={varColors} onChange={e => setVarColors(e.target.value)} /></Field>
                <Field label="Trục 2 (Kích thước / Đời xe)"><input value={varSizes} onChange={e => setVarSizes(e.target.value)} /></Field>
                <div style={{ alignSelf: 'flex-end' }}>
                  <button type="button" className="btn sm" onClick={() => generateVariants(detailProd.id)}>+ Sinh Ma trận Biến thể</button>
                </div>
              </div>
              {(detailProd.variants || []).length > 0 ? (
                <div className="table-wrap">
                  <table>
                    <thead><tr><th>SKU Biến thể</th><th>Màu</th><th>Size</th><th className="right">Giá bán</th><th className="right">Tồn</th><th></th></tr></thead>
                    <tbody>
                      {detailProd.variants.map(v => (
                        <tr key={v.id}>
                          <td className="mono"><b>{v.skuCode}</b></td>
                          <td>{v.color}</td>
                          <td>{v.size}</td>
                          <td className="right tnum">{fmtMoney(v.salePrice)}</td>
                          <td className="right tnum">{v.stockQty}</td>
                          <td className="right"><button type="button" className="btn gray xs" onClick={() => deleteVariantRow(detailProd.id, v.id)}>×</button></td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              ) : <p className="muted" style={{ margin: 0 }}>Chưa có biến thể. Nhập 2 trục rồi nhấn Sinh Ma trận Biến thể.</p>}
            </div>

            <div className="section-h">Thông tin mở rộng</div>
            <div className="dl">
              {[1, 2, 3, 4, 5].map(n => (
                <div className="dl-item" key={n}>
                  <span className="k">{customFieldMap[`CustomField${n}`] || `Trường mở rộng ${n}`}</span>
                  <span className="v">{detailProd[`customField${n}`] || '—'}</span>
                </div>
              ))}
            </div>

            <div className="section-h">Bảng giá theo phiên bản &amp; quy cách ({detailPrices.length})</div>
            {detailPrices.length > 0 ? (
              <div className="table-wrap" style={{ marginBottom: 14 }}>
                <table>
                  <thead>
                    <tr>
                      <th>ĐVT</th>
                      <th>Khu vực</th>
                      <th>Nhóm KH</th>
                      <th className="right">Giá bán</th>
                      <th className="right">Chiết khấu</th>
                      <th>Hiệu lực</th>
                    </tr>
                  </thead>
                  <tbody>
                    {detailPrices.map(sp => (
                      <tr key={sp.id}>
                        <td><span className="pill">{sp.unitCode}</span></td>
                        <td>{sp.areaCode || 'ALL'}</td>
                        <td>{sp.customerGrpCode || 'ALL'}</td>
                        <td className="right tnum" style={{ fontWeight: 700, color: 'var(--brand)' }}>{fmtMoney(sp.sellPrice)}</td>
                        <td className="right tnum">{fmtMoney(sp.discountVnd)}</td>
                        <td><StatusBadge active={sp.flagActive === '1'} textOn="Áp dụng" textOff="Ngừng" /></td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            ) : (
              <p className="muted" style={{ marginBottom: 14 }}>Chưa có cấu hình giá riêng; sử dụng giá niêm yết gốc {fmtMoney(detailProd.salePrice)}.</p>
            )}

            <div className="split-2">
              <div>
                <div className="section-h">Đơn vị tính quy đổi ({(detailProd.units || []).length})</div>
                {(detailProd.units || []).length > 0 ? (
                  <div className="table-wrap">
                    <table>
                      <thead><tr><th>ĐVT</th><th className="right">Hệ số</th><th className="right">Giá bán</th></tr></thead>
                      <tbody>
                        {detailProd.units.map(u => (
                          <tr key={u.id}>
                            <td><span className="pill">{u.unitCode}</span></td>
                            <td className="right tnum">×{u.valConvert}</td>
                            <td className="right tnum">{fmtMoney(u.upSell)}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                ) : <p className="muted">Chỉ dùng ĐVT cơ bản ({detailProd.uom}).</p>}
              </div>

              <div>
                <div className="section-h">Thuộc tính kỹ thuật ({(detailProd.attributes || []).length})</div>
                {(detailProd.attributes || []).length > 0 ? (
                  <div className="table-wrap">
                    <table>
                      <thead><tr><th>Thuộc tính</th><th>Giá trị</th></tr></thead>
                      <tbody>
                        {detailProd.attributes.map((a, i) => (
                          <tr key={i}><td style={{ fontWeight: 600 }}>{a.name}</td><td>{a.value}</td></tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                ) : <p className="muted">Chưa khai báo thuộc tính.</p>}
              </div>
            </div>

            <div className="section-h">Định mức BOM &amp; Thành phần ({(detailProd.bom || []).length})</div>
            {(detailProd.bom || []).length > 0 ? (
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Mã thành phần</th>
                      <th>Tên thành phần</th>
                      <th>ĐVT</th>
                      <th className="right">SL</th>
                      <th className="right">Thành tiền bán</th>
                    </tr>
                  </thead>
                  <tbody>
                    {detailProd.bom.map((b, i) => (
                      <tr key={b.id || i}>
                        <td className="mono">{b.componentCodeUser || b.componentCode}</td>
                        <td>{b.componentName}</td>
                        <td>{b.uom}</td>
                        <td className="right tnum">{b.quantity}</td>
                        <td className="right tnum" style={{ fontWeight: 600 }}>{fmtMoney(b.amountSell ?? (Number(b.quantity) * Number(b.upSell || 0)))}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            ) : <p className="muted" style={{ margin: 0 }}>Sản phẩm không cấu hình thành phần BOM.</p>}
          </>
        )}
      </DetailDrawer>

      {editingId !== null && (
        <ProductEditorModal
          id={editingId}
          groups={groups}
          allProducts={rows}
          customFieldMap={customFieldMap}
          onGroupsChanged={loadGroups}
          onClose={() => setEditingId(null)}
          onSaved={(savedMsg) => {
            setEditingId(null)
            setMsg({ ok: true, text: savedMsg || 'Đã lưu hàng hóa thành công!' })
            loadProducts()
          }}
        />
      )}
    </>
  )
}

export function ProductEditorModal({ id, groups, allProducts, customFieldMap = {}, onGroupsChanged, onClose, onSaved }) {
  const isNew = id === 0
  const [tab, setTab] = useState('general') // general | units_attrs | bom | other
  const [p, setP] = useState(() => EMPTY_PRODUCT())
  const [loading, setLoading] = useState(!isNew)
  const [saving, setSaving] = useState(false)
  const [err, setErr] = useState('')

  // Popup pickers
  const [picker, setPicker] = useState(null) // 'group' | 'brand' | 'uom' | 'vat' | 'root' | 'ingredient'
  const [ingredientRows, setIngredientRows] = useState([])
  const [ingredientLoading, setIngredientLoading] = useState(false)
  const [quickGroup, setQuickGroup] = useState(false)
  const [qgCode, setQgCode] = useState('')
  const [qgName, setQgName] = useState('')

  useEffect(() => {
    if (isNew) return
    setLoading(true)
    api.product(id)
      .then(r => {
        const d = r.data
        setP({
          ...EMPTY_PRODUCT(),
          ...d,
          groupId: d.groupId ?? '',
          attributes: d.attributes || [],
          bom: d.bom || [],
          units: d.units || []
        })
      })
      .catch(e => setErr(e.message))
      .finally(() => setLoading(false))
  }, [id, isNew])

  const up = (k, v) => setP(prev => ({ ...prev, [k]: v }))

  const imageList = useMemo(() => parseJsonSafe(p.productImagePathList, []), [p.productImagePathList])
  const fileList = useMemo(() => parseJsonSafe(p.productFilePathList, []), [p.productFilePathList])

  const setImageList = (arr) => up('productImagePathList', JSON.stringify(arr))
  const setFileList = (arr) => up('productFilePathList', JSON.stringify(arr))

  const searchIngredients = async (kw = '') => {
    setIngredientLoading(true)
    try {
      const r = await api.searchIngredients({ q: kw, excludeProductId: p.id || '' })
      setIngredientRows(r.data || [])
    } catch (e) {
      setErr(e.message)
    } finally {
      setIngredientLoading(false)
    }
  }

  const openIngredientPicker = () => {
    setPicker('ingredient')
    searchIngredients('')
  }

  const handleSave = async () => {
    setErr('')
    setSaving(true)
    try {
      const payload = {
        id: p.id,
        code: (p.code || p.productCodeUser || '').trim(),
        productCodeUser: (p.productCodeUser || p.code || '').trim(),
        productType: p.productType,
        productLevelSys: p.productLevelSys,
        productCodeBase: p.productCodeBase || null,
        productCodeRoot: p.productCodeRoot || null,
        productCodeNetwork: p.productCodeNetwork || null,
        name: (p.name || '').trim(),
        productNameEn: p.productNameEn || null,
        groupId: p.groupId ? Number(p.groupId) : null,
        productGrpCode: p.productGrpCode || null,
        brandCode: p.brandCode || null,
        brandName: p.brandName || null,
        uom: (p.uom || 'cái').trim(),
        valConvert: Number(p.valConvert) || 1,
        barcode: p.barcode || null,
        vatRateCode: p.vatRateCode || null,
        gtin: p.gtin || null,
        ssccType: p.ssccType || null,
        costPrice: Number(p.costPrice) || 0,
        salePrice: Number(p.salePrice) || 0,
        flagSell: p.flagSell,
        flagBuy: p.flagBuy,
        qtyMinSt: Number(p.qtyMinSt) || 0,
        qtyEffSt: Number(p.qtyEffSt) || 0,
        qtyMaxSt: Number(p.qtyMaxSt) || 0,
        flagSerial: p.flagSerial,
        flagLot: p.flagLot,
        flagFg: p.flagFg,
        productStd: p.productStd || null,
        productExpiry: p.productExpiry || null,
        productQuyCach: p.productQuyCach || null,
        productMnfUrl: p.productMnfUrl || null,
        productIntro: p.productIntro || null,
        productUserGuide: p.productUserGuide || null,
        productDrawing: p.productDrawing || null,
        productOrigin: p.productOrigin || null,
        imageUrl: p.imageUrl || (imageList[0] || null),
        productImagePathList: p.productImagePathList,
        productFilePathList: p.productFilePathList,
        listOfPrdDynamicFieldValue: p.listOfPrdDynamicFieldValue,
        description: p.description || null,
        flagActive: p.flagActive,
        status: p.flagActive === '0' ? 1 : 0,
        approvalStatus: p.approvalStatus || (isNew ? 'Draft' : undefined),
        weightGram: Number(p.weightGram) || 0,
        lengthCm: Number(p.lengthCm) || 0,
        widthCm: Number(p.widthCm) || 0,
        heightCm: Number(p.heightCm) || 0,
        customField1: p.customField1 || null,
        customField2: p.customField2 || null,
        customField3: p.customField3 || null,
        customField4: p.customField4 || null,
        customField5: p.customField5 || null,
        attributes: (p.attributes || []).filter(a => a.name && a.name.trim()),
        bom: (p.bom || []).filter(b => b.componentCode || b.componentName).map(b => ({
          componentCode: b.componentCode,
          componentCodeUser: b.componentCodeUser || b.componentCode,
          componentName: b.componentName,
          quantity: Number(b.quantity) || 1,
          scrapPct: Number(b.scrapPct) || 0,
          uom: b.uom || 'cái',
          upBuy: Number(b.upBuy) || 0,
          upSell: Number(b.upSell) || 0
        })),
        units: (p.units || []).filter(u => u.unitCode && u.unitCode.trim()).map(u => ({
          unitCode: u.unitCode.trim(),
          valConvert: Number(u.valConvert) || 1,
          upBuy: Number(u.upBuy) || 0,
          upSell: Number(u.upSell) || 0,
          flagSell: u.flagSell || '1',
          flagBuy: u.flagBuy || '1',
          productLevelSys: u.productLevelSys || 'L2PRD'
        }))
      }
      await api.saveProduct(payload)
      onSaved(isNew ? `Đã tạo mới hàng hóa "${payload.productCodeUser}"!` : `Đã cập nhật hàng hóa "${payload.productCodeUser}"!`)
    } catch (e) {
      setErr(e.message)
    } finally {
      setSaving(false)
    }
  }

  const createQuickGroup = async () => {
    if (!qgName.trim()) { setErr('Cần nhập tên nhóm mới.'); return }
    try {
      const res = await api.createGroup({ code: qgCode.trim().toUpperCase(), name: qgName.trim() })
      await onGroupsChanged()
      up('groupId', res.data.id)
      up('productGrpCode', qgCode.trim().toUpperCase())
      up('group', qgName.trim())
      setQuickGroup(false); setQgCode(''); setQgName('')
    } catch (e) {
      setErr(e.message)
    }
  }

  const bomBuyTotal = (p.bom || []).reduce((s, b) => s + (Number(b.quantity) || 0) * (Number(b.upBuy) || 0), 0)
  const bomSellTotal = (p.bom || []).reduce((s, b) => s + (Number(b.quantity) || 0) * (Number(b.upSell) || 0), 0)

  return (
    <Modal
      title={isNew ? 'Tạo mới hàng hóa (ProductInformation)' : `Cập nhật hàng hóa: ${p.productCodeUser || p.code} — ${p.name}`}
      onClose={onClose}
      xl
      footer={
        <>
          {p.updatedAt && <span className="muted" style={{ marginRight: 'auto', fontSize: 12 }}>Cập nhật cuối: {fmtDateTime(p.updatedAt)}</span>}
          <button type="button" className="btn gray" onClick={onClose}>Đóng</button>
          <button type="button" className="btn" disabled={saving || loading} onClick={handleSave}>
            {saving ? 'Đang lưu…' : 'Lưu hàng hóa'}
          </button>
        </>
      }
    >
      {err && <Flash msg={{ ok: false, text: err }} onClose={() => setErr('')} />}
      {loading ? (
        <p className="muted">Đang tải chi tiết sản phẩm…</p>
      ) : (
        <>
          <div className="tabs">
            <button type="button" className={`tab-btn ${tab === 'general' ? 'active' : ''}`} onClick={() => setTab('general')}>1. Thông tin chung & Giá</button>
            <button type="button" className={`tab-btn ${tab === 'units_attrs' ? 'active' : ''}`} onClick={() => setTab('units_attrs')}>
              2. ĐVT quy đổi ({p.units.length}) & Thuộc tính ({p.attributes.length})
            </button>
            <button type="button" className={`tab-btn ${tab === 'bom' ? 'active' : ''}`} onClick={() => setTab('bom')}>
              3. Thành phần BOM ({p.bom.length})
            </button>
            <button type="button" className={`tab-btn ${tab === 'other' ? 'active' : ''}`} onClick={() => setTab('other')}>
              4. Quản lý kho, Ảnh & Mô tả khác
            </button>
          </div>

          {tab === 'general' && (
            <>
              <div className="form-grid-3">
                <Field label="Mã hàng hóa (ProductCodeUser) *">
                  <input
                    value={p.productCodeUser || ''}
                    onChange={e => {
                      const val = e.target.value
                      setP(prev => ({
                        ...prev,
                        productCodeUser: val,
                        code: isNew ? val : prev.code
                      }))
                    }}
                    placeholder="VD: PT-TEST-001"
                  />
                </Field>
                <Field label="Mã hệ thống (Code)">
                  <input value={p.code || ''} onChange={e => up('code', e.target.value)} disabled={!isNew} placeholder="Tự khớp mã hàng" />
                </Field>
                <Field label="Loại hàng hóa (ProductType) *">
                  <select value={p.productType} onChange={e => up('productType', e.target.value)}>
                    <option value="PRODUCT">Hàng hóa (PRODUCT)</option>
                    <option value="SERVICE">Dịch vụ (SERVICE)</option>
                    <option value="COMBO">Combo / Gói (COMBO)</option>
                  </select>
                </Field>
              </div>

              <div className="form-grid" style={{ marginTop: 10 }}>
                <Field label="Trọng lượng (gram)"><input type="number" min="0" value={p.weightGram || 0} onChange={e => up('weightGram', e.target.value)} /></Field>
                <Field label="Chiều dài (cm)"><input type="number" min="0" value={p.lengthCm || 0} onChange={e => up('lengthCm', e.target.value)} /></Field>
                <Field label="Chiều rộng (cm)"><input type="number" min="0" value={p.widthCm || 0} onChange={e => up('widthCm', e.target.value)} /></Field>
                <Field label="Chiều cao (cm)"><input type="number" min="0" value={p.heightCm || 0} onChange={e => up('heightCm', e.target.value)} /></Field>
              </div>

              <div className="form-grid-2" style={{ marginTop: 10 }}>
                <Field label="Tên hàng hóa *">
                  <input value={p.name || ''} onChange={e => up('name', e.target.value)} placeholder="Nhập tên sản phẩm…" />
                </Field>
                <Field label="Tên tiếng Anh (ProductNameEN)">
                  <input value={p.productNameEn || ''} onChange={e => up('productNameEn', e.target.value)} placeholder="English product name…" />
                </Field>
              </div>

              <div className="form-grid-3" style={{ marginTop: 10 }}>
                <Field label="Nhóm hàng hóa (ProductGrpCode) *">
                  <div className="input-group">
                    <select value={p.groupId || ''} onChange={e => {
                      const g = groups.find(x => String(x.id) === e.target.value)
                      setP(prev => ({ ...prev, groupId: e.target.value, productGrpCode: g?.code || '', group: g?.name || '' }))
                    }}>
                      <option value="">— Chọn nhóm —</option>
                      {groups.map(g => <option key={g.id} value={g.id}>{g.code} — {g.name}</option>)}
                    </select>
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('group')}>Chọn…</button>
                    <button type="button" className="btn gray sm" onClick={() => setQuickGroup(v => !v)} title="Tạo nhanh nhóm mới">+</button>
                  </div>
                </Field>

                <Field label="Nhãn hiệu (BrandCode)">
                  <div className="input-group">
                    <input
                      value={p.brandCode ? `${p.brandCode}${p.brandName ? ` — ${p.brandName}` : ''}` : ''}
                      readOnly
                      placeholder="Chọn nhãn hiệu…"
                    />
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('brand')}>Chọn…</button>
                  </div>
                </Field>

                <Field label="ĐVT cơ bản (UnitCode) *">
                  <div className="input-group">
                    <input value={p.uom || ''} onChange={e => up('uom', e.target.value)} placeholder="cái / bộ / lít…" />
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('uom')}>Chọn…</button>
                  </div>
                </Field>
              </div>

              {quickGroup && (
                <div className="card" style={{ marginTop: 10, background: '#f8fafc', padding: 12 }}>
                  <div className="row">
                    <Field label="Mã nhóm mới"><input value={qgCode} onChange={e => setQgCode(e.target.value)} placeholder="VD: PHUTUNG" /></Field>
                    <Field label="Tên nhóm mới *"><input value={qgName} onChange={e => setQgName(e.target.value)} placeholder="VD: Phụ tùng gầm" /></Field>
                    <div style={{ flex: 'none', alignSelf: 'flex-end' }}>
                      <button type="button" className="btn sm" onClick={createQuickGroup}>Lưu nhóm</button>
                    </div>
                  </div>
                </div>
              )}

              <div className="form-grid" style={{ marginTop: 10 }}>
                <Field label="Giá mua (UPBuy)">
                  <input type="number" min="0" value={p.costPrice} onChange={e => up('costPrice', e.target.value)} />
                </Field>
                <Field label="Giá bán (UPSell)">
                  <input type="number" min="0" value={p.salePrice} onChange={e => up('salePrice', e.target.value)} />
                </Field>
                <Field label="Thuế suất VAT">
                  <div className="input-group">
                    <input value={p.vatRateCode || ''} onChange={e => up('vatRateCode', e.target.value)} />
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('vat')}>Chọn…</button>
                  </div>
                </Field>
                <Field label="Mã vạch (Barcode)">
                  <input value={p.barcode || ''} onChange={e => up('barcode', e.target.value)} />
                </Field>
                <Field label="GTIN (chữ số)">
                  <input value={p.gtin || ''} onChange={e => up('gtin', e.target.value)} placeholder="VD: 8930000001234" />
                </Field>
              </div>

              <div className="form-grid" style={{ marginTop: 10 }}>
                <Field label="Cấp hệ thống">
                  <select value={p.productLevelSys} onChange={e => up('productLevelSys', e.target.value)}>
                    <option value="ROOTPRD">ROOTPRD (Sản phẩm gốc)</option>
                    <option value="BASEPRD">BASEPRD (Biến thể cơ sở)</option>
                    <option value="L2PRD">L2PRD (ĐVT quy đổi)</option>
                  </select>
                </Field>
                <Field label="Mã gốc (ProductCodeRoot)">
                  <div className="input-group">
                    <input value={p.productCodeRoot || ''} onChange={e => up('productCodeRoot', e.target.value)} placeholder="Mặc định = mã SP" />
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('root')}>Chọn…</button>
                  </div>
                </Field>
                <Field label="Tồn nhỏ nhất (QtyMinSt)">
                  <input type="number" min="0" value={p.qtyMinSt} onChange={e => up('qtyMinSt', e.target.value)} />
                </Field>
                <Field label="Tồn tối ưu (QtyEffSt)">
                  <input type="number" min="0" value={p.qtyEffSt} onChange={e => up('qtyEffSt', e.target.value)} />
                </Field>
                <Field label="Tồn lớn nhất (QtyMaxSt)">
                  <input type="number" min="0" value={p.qtyMaxSt} onChange={e => up('qtyMaxSt', e.target.value)} />
                </Field>
              </div>

              <div className="toolbar" style={{ marginTop: 12, marginBottom: 4 }}>
                <label className={`check-chip ${p.flagSell === '1' ? 'on' : ''}`}>
                  <input type="checkbox" checked={p.flagSell === '1'} onChange={e => up('flagSell', e.target.checked ? '1' : '0')} /> Được bán (FlagSell)
                </label>
                <label className={`check-chip ${p.flagBuy === '1' ? 'on' : ''}`}>
                  <input type="checkbox" checked={p.flagBuy === '1'} onChange={e => up('flagBuy', e.target.checked ? '1' : '0')} /> Được mua (FlagBuy)
                </label>
                <label className={`check-chip ${p.flagFg === '1' ? 'on' : ''}`}>
                  <input type="checkbox" checked={p.flagFg === '1'} onChange={e => up('flagFg', e.target.checked ? '1' : '0')} /> Thành phẩm (FlagFG)
                </label>
                <label className={`check-chip ${p.flagActive !== '0' ? 'on' : ''}`}>
                  <input type="checkbox" checked={p.flagActive !== '0'} onChange={e => up('flagActive', e.target.checked ? '1' : '0')} /> Đang kinh doanh
                </label>
              </div>

              <div style={{ marginTop: 10 }}>
                <Field label="Mô tả / Ghi chú (Remark)">
                  <textarea rows={2} value={p.description || ''} onChange={e => up('description', e.target.value)} />
                </Field>
              </div>
            </>
          )}

          {tab === 'units_attrs' && (
            <div className="split-2">
              <div>
                <div className="toolbar" style={{ marginBottom: 8 }}>
                  <h3 style={{ margin: 0 }}>Đơn vị tính quy đổi (ListUnitCode / L2PRD)</h3>
                  <div className="sp" />
                  <button
                    type="button"
                    className="btn ghost sm"
                    disabled={p.flagSerial === '1'}
                    onClick={() => up('units', [...p.units, { unitCode: '', valConvert: 1, upBuy: 0, upSell: 0, flagSell: '1', flagBuy: '1', productLevelSys: 'L2PRD' }])}
                  >
                    + Thêm ĐVT quy đổi
                  </button>
                </div>
                {p.flagSerial === '1' && <div className="flash warn">Sản phẩm quản lý Serial không được có đơn vị quy đổi.</div>}
                <div className="table-wrap">
                  <table>
                    <thead><tr><th>ĐVT phụ</th><th>Hệ số</th><th>Giá mua</th><th>Giá bán</th><th>Bán/Mua</th><th></th></tr></thead>
                    <tbody>
                      {p.units.map((u, idx) => (
                        <tr key={idx}>
                          <td><input value={u.unitCode || ''} onChange={e => up('units', p.units.map((x, j) => j === idx ? { ...x, unitCode: e.target.value } : x))} placeholder="VD: hộp 10" /></td>
                          <td style={{ width: 75 }}><input type="number" min="0.01" step="any" value={u.valConvert} onChange={e => up('units', p.units.map((x, j) => j === idx ? { ...x, valConvert: e.target.value } : x))} /></td>
                          <td style={{ width: 105 }}><input type="number" min="0" value={u.upBuy} onChange={e => up('units', p.units.map((x, j) => j === idx ? { ...x, upBuy: e.target.value } : x))} /></td>
                          <td style={{ width: 105 }}><input type="number" min="0" value={u.upSell} onChange={e => up('units', p.units.map((x, j) => j === idx ? { ...x, upSell: e.target.value } : x))} /></td>
                          <td style={{ whiteSpace: 'nowrap' }}>
                            <label title="Bán"><input type="checkbox" checked={u.flagSell !== '0'} onChange={e => up('units', p.units.map((x, j) => j === idx ? { ...x, flagSell: e.target.checked ? '1' : '0' } : x))} /> B</label>{' '}
                            <label title="Mua"><input type="checkbox" checked={u.flagBuy !== '0'} onChange={e => up('units', p.units.map((x, j) => j === idx ? { ...x, flagBuy: e.target.checked ? '1' : '0' } : x))} /> M</label>
                          </td>
                          <td><button type="button" className="btn gray sm" onClick={() => up('units', p.units.filter((_, j) => j !== idx))}>×</button></td>
                        </tr>
                      ))}
                      {p.units.length === 0 && <tr><td colSpan={6} className="muted center">Chưa có ĐVT quy đổi phụ.</td></tr>}
                    </tbody>
                  </table>
                </div>
              </div>

              <div>
                <div className="toolbar" style={{ marginBottom: 8 }}>
                  <h3 style={{ margin: 0 }}>Thuộc tính kỹ thuật (Prd_Attribute)</h3>
                  <div className="sp" />
                  <button type="button" className="btn ghost sm" onClick={() => up('attributes', [...p.attributes, { name: '', value: '' }])}>+ Thêm thuộc tính</button>
                </div>
                <div className="table-wrap">
                  <table>
                    <thead><tr><th>Tên thuộc tính</th><th>Giá trị</th><th></th></tr></thead>
                    <tbody>
                      {p.attributes.map((a, idx) => (
                        <tr key={idx}>
                          <td><input value={a.name || ''} onChange={e => up('attributes', p.attributes.map((x, j) => j === idx ? { ...x, name: e.target.value } : x))} placeholder="VD: Hãng, Chất liệu…" /></td>
                          <td><input value={a.value || ''} onChange={e => up('attributes', p.attributes.map((x, j) => j === idx ? { ...x, value: e.target.value } : x))} placeholder="VD: Ceramic…" /></td>
                          <td><button type="button" className="btn gray sm" onClick={() => up('attributes', p.attributes.filter((_, j) => j !== idx))}>×</button></td>
                        </tr>
                      ))}
                      {p.attributes.length === 0 && <tr><td colSpan={3} className="muted center">Chưa có thuộc tính động.</td></tr>}
                    </tbody>
                  </table>
                </div>
              </div>
            </div>
          )}

          {tab === 'bom' && (
            <>
              <div className="toolbar">
                <div>
                  <h3 style={{ margin: 0 }}>Thành phần nguyên vật liệu / Combo (Prd_BOM)</h3>
                  <span className="muted" style={{ fontSize: 12 }}>Combo bắt buộc có ít nhất 1 thành phần và không chứa Combo khác hoặc hàng Serial/LOT.</span>
                </div>
                <div className="sp" />
                <button type="button" className="btn ghost sm" onClick={openIngredientPicker}>+ Chọn từ danh mục SP</button>
                <button type="button" className="btn gray sm" onClick={() => up('bom', [...p.bom, { componentCode: '', componentName: '', quantity: 1, uom: 'cái', upBuy: 0, upSell: 0 }])}>+ Dòng trống</button>
              </div>
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Mã thành phần</th>
                      <th>Tên thành phần</th>
                      <th style={{ width: 80 }}>Số lượng</th>
                      <th style={{ width: 72 }}>Hao hụt %</th>
                      <th style={{ width: 85 }}>ĐVT</th>
                      <th className="right">Đơn giá mua</th>
                      <th className="right">Đơn giá bán</th>
                      <th className="right">Thành tiền bán</th>
                      <th></th>
                    </tr>
                  </thead>
                  <tbody>
                    {p.bom.map((b, idx) => (
                      <tr key={idx}>
                        <td><input value={b.componentCode || ''} onChange={e => up('bom', p.bom.map((x, j) => j === idx ? { ...x, componentCode: e.target.value } : x))} placeholder="Mã SP" /></td>
                        <td><input value={b.componentName || ''} onChange={e => up('bom', p.bom.map((x, j) => j === idx ? { ...x, componentName: e.target.value } : x))} placeholder="Tên thành phần" /></td>
                        <td><input type="number" min="0.01" step="any" value={b.quantity} onChange={e => up('bom', p.bom.map((x, j) => j === idx ? { ...x, quantity: e.target.value } : x))} /></td>
                        <td><input type="number" min="0" step="0.5" value={b.scrapPct || 0} onChange={e => up('bom', p.bom.map((x, j) => j === idx ? { ...x, scrapPct: e.target.value } : x))} /></td>
                        <td><input value={b.uom || ''} onChange={e => up('bom', p.bom.map((x, j) => j === idx ? { ...x, uom: e.target.value } : x))} /></td>
                        <td><input type="number" min="0" value={b.upBuy || 0} onChange={e => up('bom', p.bom.map((x, j) => j === idx ? { ...x, upBuy: e.target.value } : x))} /></td>
                        <td><input type="number" min="0" value={b.upSell || 0} onChange={e => up('bom', p.bom.map((x, j) => j === idx ? { ...x, upSell: e.target.value } : x))} /></td>
                        <td className="right" style={{ fontWeight: 600 }}>{fmtMoney((Number(b.quantity) || 0) * (Number(b.upSell) || 0))}</td>
                        <td><button type="button" className="btn gray sm" onClick={() => up('bom', p.bom.filter((_, j) => j !== idx))}>×</button></td>
                      </tr>
                    ))}
                    {p.bom.length === 0 && <tr><td colSpan={9} className="muted center" style={{ padding: 18 }}>Chưa có dòng thành phần BOM.</td></tr>}
                  </tbody>
                  {p.bom.length > 0 && (
                    <tfoot>
                      <tr>
                        <th colSpan={5} className="right">Tổng cộng BOM</th>
                        <th className="right">{fmtMoney(bomBuyTotal)}</th>
                        <th></th>
                        <th className="right">{fmtMoney(bomSellTotal)}</th>
                        <th></th>
                      </tr>
                    </tfoot>
                  )}
                </table>
              </div>
            </>
          )}

          {tab === 'other' && (
            <>
              <div className="toolbar" style={{ marginBottom: 10 }}>
                <label className={`check-chip ${p.flagSerial === '1' ? 'on' : ''}`}>
                  <input type="checkbox" checked={p.flagSerial === '1'} onChange={e => {
                    const on = e.target.checked
                    setP(prev => ({ ...prev, flagSerial: on ? '1' : '0', flagLot: on ? '0' : prev.flagLot }))
                  }} /> Quản lý theo Serial (FlagSerial)
                </label>
                <label className={`check-chip ${p.flagLot === '1' ? 'on' : ''}`}>
                  <input type="checkbox" checked={p.flagLot === '1'} onChange={e => {
                    const on = e.target.checked
                    setP(prev => ({ ...prev, flagLot: on ? '1' : '0', flagSerial: on ? '0' : prev.flagSerial }))
                  }} /> Quản lý theo Lô LOT (FlagLot)
                </label>
                <span className="muted" style={{ fontSize: 12 }}>(Serial và LOT loại trừ lẫn nhau theo quy chuẩn quản lý kho)</span>
              </div>

              <div className="form-grid-3">
                <Field label="Xuất xứ (ProductOrigin)"><input value={p.productOrigin || ''} onChange={e => up('productOrigin', e.target.value)} /></Field>
                <Field label="Tiêu chuẩn (ProductStd)"><input value={p.productStd || ''} onChange={e => up('productStd', e.target.value)} /></Field>
                <Field label="Hạn sử dụng (ProductExpiry)"><input value={p.productExpiry || ''} onChange={e => up('productExpiry', e.target.value)} /></Field>
                <Field label="Quy cách đóng gói (ProductQuyCach)"><input value={p.productQuyCach || ''} onChange={e => up('productQuyCach', e.target.value)} /></Field>
                <Field label="Link quy trình SX (ProductMnfUrl)"><input value={p.productMnfUrl || ''} onChange={e => up('productMnfUrl', e.target.value)} /></Field>
                <Field label="Bản vẽ kỹ thuật (ProductDrawing)">
                  <div className="input-group">
                    <input value={p.productDrawing || ''} onChange={e => up('productDrawing', e.target.value)} />
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('media_drawing')}>Media…</button>
                  </div>
                </Field>
              </div>

              <div className="form-grid" style={{ marginTop: 10 }}>
                <Field label="Trọng lượng (gram)"><input type="number" min="0" value={p.weightGram || 0} onChange={e => up('weightGram', e.target.value)} /></Field>
                <Field label="Chiều dài (cm)"><input type="number" min="0" value={p.lengthCm || 0} onChange={e => up('lengthCm', e.target.value)} /></Field>
                <Field label="Chiều rộng (cm)"><input type="number" min="0" value={p.widthCm || 0} onChange={e => up('widthCm', e.target.value)} /></Field>
                <Field label="Chiều cao (cm)"><input type="number" min="0" value={p.heightCm || 0} onChange={e => up('heightCm', e.target.value)} /></Field>
              </div>

              <div className="form-grid-2" style={{ marginTop: 10 }}>
                <Field label="Giới thiệu sản phẩm (ProductIntro)"><textarea rows={2} value={p.productIntro || ''} onChange={e => up('productIntro', e.target.value)} /></Field>
                <Field label="Hướng dẫn sử dụng (ProductUserGuide)"><textarea rows={2} value={p.productUserGuide || ''} onChange={e => up('productUserGuide', e.target.value)} /></Field>
              </div>

              <div className="split-2" style={{ marginTop: 12 }}>
                <div className="card" style={{ margin: 0, padding: 12 }}>
                  <div className="toolbar" style={{ marginBottom: 6 }}>
                    <h3 style={{ margin: 0 }}>Danh sách ảnh SP (tối đa 5)</h3>
                    <div className="sp" />
                    <button type="button" className="btn ghost sm" disabled={imageList.length >= 5} onClick={() => setPicker('media_images')}>+ Chọn từ Media (Popups)</button>
                    <button type="button" className="btn gray sm" disabled={imageList.length >= 5} onClick={() => setImageList([...imageList, ''])}>+ URL</button>
                  </div>
                  <VinaImageUploader
                    label="Tải ảnh đại diện (lưu trong DB)"
                    value={p.imageUrl || ''}
                    onChange={url => up('imageUrl', url)}
                    uploadEndpoint="/api/v1/media/upload"
                    ownerType="product"
                    ownerId={p.code || ''}
                  />
                  <Field label="Ảnh đại diện chính (ImageUrl)">
                    <div className="input-group">
                      <input value={p.imageUrl || ''} onChange={e => up('imageUrl', e.target.value)} placeholder="URL ảnh đại diện sản phẩm…" />
                      <button type="button" className="btn ghost sm" onClick={() => setPicker('media_thumb')}>Chọn Media…</button>
                    </div>
                  </Field>
                  {imageList.map((url, idx) => (
                    <div className="input-group" key={idx} style={{ marginTop: 6 }}>
                      <input value={url} onChange={e => setImageList(imageList.map((u, j) => j === idx ? e.target.value : u))} placeholder={`URL ảnh #${idx + 1}`} />
                      <button type="button" className="btn gray sm" onClick={() => setImageList(imageList.filter((_, j) => j !== idx))}>×</button>
                    </div>
                  ))}
                </div>

                <div className="card" style={{ margin: 0, padding: 12 }}>
                  <div className="toolbar" style={{ marginBottom: 6 }}>
                    <h3 style={{ margin: 0 }}>Tệp đính kèm / Catalogue</h3>
                    <div className="sp" />
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('media_files')}>+ Chọn từ Media (Popups)</button>
                    <button type="button" className="btn gray sm" onClick={() => setFileList([...fileList, { name: '', path: '', type: 'PDF' }])}>+ Tệp</button>
                  </div>
                  {fileList.map((f, idx) => (
                    <div className="row" key={idx} style={{ marginTop: 6 }}>
                      <input value={f.name || ''} onChange={e => setFileList(fileList.map((x, j) => j === idx ? { ...x, name: e.target.value } : x))} placeholder="Tên tài liệu" />
                      <input value={f.path || ''} onChange={e => setFileList(fileList.map((x, j) => j === idx ? { ...x, path: e.target.value } : x))} placeholder="Đường dẫn URL" />
                      <button type="button" className="btn gray sm" style={{ flex: 'none' }} onClick={() => setFileList(fileList.filter((_, j) => j !== idx))}>×</button>
                    </div>
                  ))}
                  {fileList.length === 0 && <p className="muted" style={{ margin: '8px 0 0' }}>Chưa có tệp đính kèm.</p>}
                </div>
              </div>

              <div className="section-t">Thông tin mở rộng theo cấu hình</div>
              <div className="form-grid">
                {[1, 2, 3, 4, 5].map(n => (
                  <Field key={n} label={customFieldMap[`CustomField${n}`] || `Trường mở rộng ${n}`}>
                    <input value={p[`customField${n}`] || ''} onChange={e => up(`customField${n}`, e.target.value)} />
                  </Field>
                ))}
              </div>
            </>
          )}
        </>
      )}

      {picker === 'group' && (
        <PopupPickerModal
          title="Chọn Nhóm hàng hóa (ProductGroup)"
          rows={groups}
          rowKey={r => r.id}
          columns={[
            { label: 'Mã nhóm', key: 'code', mono: true },
            { label: 'Tên nhóm hàng hóa', key: 'name' }
          ]}
          onPick={g => {
            setP(prev => ({ ...prev, groupId: g.id, productGrpCode: g.code, group: g.name }))
            setPicker(null)
          }}
          onClose={() => setPicker(null)}
        />
      )}

      {picker === 'brand' && (
        <PopupPickerModal
          title="Chọn Nhãn hiệu (Brand)"
          rows={MASTER_BRANDS}
          rowKey={r => r.code}
          columns={[
            { label: 'Mã nhãn hiệu', key: 'code', mono: true },
            { label: 'Tên nhãn hiệu', key: 'name' }
          ]}
          onPick={b => {
            setP(prev => ({ ...prev, brandCode: b.code, brandName: b.name }))
            setPicker(null)
          }}
          onClose={() => setPicker(null)}
        />
      )}

      {picker === 'uom' && (
        <PopupPickerModal
          title="Chọn Đơn vị tính (UnitCode)"
          rows={MASTER_UOMS}
          rowKey={r => r.code}
          columns={[
            { label: 'Mã ĐVT', key: 'code', mono: true },
            { label: 'Mô tả', key: 'name' }
          ]}
          onPick={u => {
            up('uom', u.code)
            setPicker(null)
          }}
          onClose={() => setPicker(null)}
        />
      )}

      {picker === 'vat' && (
        <PopupPickerModal
          title="Chọn Thuế suất VAT (VATRateCode)"
          rows={MASTER_VAT_RATES}
          rowKey={r => r.code}
          columns={[
            { label: 'Mã thuế', key: 'code', mono: true },
            { label: 'Mô tả', key: 'name' }
          ]}
          onPick={v => {
            up('vatRateCode', v.code)
            setPicker(null)
          }}
          onClose={() => setPicker(null)}
        />
      )}

      {picker === 'root' && (
        <PopupPickerModal
          title="Chọn Sản phẩm gốc (ProductCodeRoot)"
          rows={allProducts}
          rowKey={r => r.code}
          columns={[
            { label: 'Mã hàng', key: 'code', mono: true },
            { label: 'Tên hàng hóa', key: 'name' },
            { label: 'Cấp', key: 'productLevelSys' }
          ]}
          onPick={rp => {
            setP(prev => ({ ...prev, productCodeRoot: rp.code, productCodeBase: prev.productCodeBase || rp.code }))
            setPicker(null)
          }}
          onClose={() => setPicker(null)}
        />
      )}

      {picker === 'ingredient' && (
        <PopupPickerModal
          title="Tìm & Chọn hàng hóa thành phần (SearchProduct)"
          rows={ingredientRows}
          loading={ingredientLoading}
          multi
          selectedKeys={(p.bom || []).map(b => b.componentCode)}
          rowKey={r => r.productCode}
          onSearch={kw => searchIngredients(kw)}
          columns={[
            { label: 'Mã hàng', key: 'productCodeUser', mono: true },
            { label: 'Tên hàng hóa', key: 'productName' },
            { label: 'Loại', key: 'productType' },
            { label: 'ĐVT', key: 'unitCode' },
            { label: 'Giá mua', right: true, render: r => fmtMoney(r.upBuy) },
            { label: 'Giá bán', right: true, render: r => fmtMoney(r.upSell) }
          ]}
          onPickMany={chosen => {
            const existMap = new Map((p.bom || []).map(b => [b.componentCode, b]))
            chosen.forEach(c => {
              if (!existMap.has(c.productCode)) {
                existMap.set(c.productCode, {
                  componentCode: c.productCode,
                  componentCodeUser: c.productCodeUser || c.productCode,
                  componentName: c.productName,
                  quantity: 1,
                  uom: c.unitCode || 'cái',
                  upBuy: c.upBuy || 0,
                  upSell: c.upSell || 0
                })
              }
            })
            up('bom', Array.from(existMap.values()))
            setPicker(null)
          }}
          onClose={() => setPicker(null)}
        />
      )}

      <MediaPickerModal
        open={picker === 'media_thumb'}
        resourceType="Images"
        title="Chọn ảnh đại diện chính"
        onPick={a => { up('imageUrl', a.urlPath); setPicker(null) }}
        onClose={() => setPicker(null)}
      />

      <MediaPickerModal
        open={picker === 'media_drawing'}
        resourceType="Images"
        title="Chọn bản vẽ kỹ thuật"
        onPick={a => { up('productDrawing', a.urlPath); setPicker(null) }}
        onClose={() => setPicker(null)}
      />

      <MediaPickerModal
        open={picker === 'media_images'}
        multi
        resourceType="Images"
        title="Chọn nhiều ảnh sản phẩm (tối đa 5)"
        onPickMany={chosen => {
          const merged = Array.from(new Set([...imageList.filter(Boolean), ...chosen.map(c => c.urlPath)])).slice(0, 5)
          setImageList(merged)
          setPicker(null)
        }}
        onClose={() => setPicker(null)}
      />

      <MediaPickerModal
        open={picker === 'media_files'}
        multi
        resourceType="Files"
        title="Chọn tài liệu đính kèm / Catalogue"
        onPickMany={chosen => {
          const next = [...fileList, ...chosen.map(c => ({ name: c.fileName, path: c.urlPath, type: (c.extension || 'FILE').toUpperCase() }))]
          setFileList(next)
          setPicker(null)
        }}
        onClose={() => setPicker(null)}
      />
    </Modal>
  )
}
