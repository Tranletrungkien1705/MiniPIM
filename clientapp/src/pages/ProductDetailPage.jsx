import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { api, buildProductSvgDataUrl, fmtDateTime, fmtMoney, mapAuditEntryForDrawer, MASTER_BRANDS, MASTER_UOMS, MASTER_VAT_RATES, parseJsonSafe, PIM_AUDIT_FIELD_LABELS, splitMediaUrls } from '../api'
import {
  ApprovalStatusBadge,
  CompletenessBadge,
  Field,
  Flash,
  PopupPickerModal,
  ProductStatusBadge,
  ProductTypeBadge,
  StatusBadge
} from '../components/UiKit'
import MediaPickerModal from '../components/MediaPickerModal'
import { Icon } from '../components/EnterprisePrimitives'
import { openVinaMediaZoom, useVinaPageExport, VinaAuditDiffDrawer, VinaImageUploader } from '../vinacore-ui/index.js'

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
  units: [],
  variants: []
})

export default function ProductDetailPage() {
  const { id: rawId } = useParams()
  const navigate = useNavigate()
  const isNew = !rawId || rawId === 'new' || rawId === '0'
  const numericId = isNew ? 0 : Number(rawId)

  const [tab, setTab] = useState('general') // general | variants | bom | media | syndication
  const [p, setP] = useState(() => EMPTY_PRODUCT())
  const [groups, setGroups] = useState([])
  const [allProducts, setAllProducts] = useState([])
  const [customFields, setCustomFields] = useState([])
  const [specPrices, setSpecPrices] = useState([])
  const [bomRollupData, setBomRollupData] = useState(null)
  const [readinessRows, setReadinessRows] = useState([])
  const [channels, setChannels] = useState([])
  const [versions, setVersions] = useState([])
  const [loading, setLoading] = useState(!isNew)
  const [saving, setSaving] = useState(false)
  const [msg, setMsg] = useState(null)

  // Workflow & Variants helpers
  const [wfActor, setWfActor] = useState('checker.mgr')
  const [wfNote, setWfNote] = useState('')
  const [varColors, setVarColors] = useState('Đen, Bạc')
  const [varSizes, setVarSizes] = useState('Tiêu chuẩn, Pro')
  const [snapshotNote, setSnapshotNote] = useState('')
  const [syncBusy, setSyncBusy] = useState(false)
  const [auditOpen, setAuditOpen] = useState(false)
  const [auditEntries, setAuditEntries] = useState([])

  const openProductAuditDiff = async () => {
    if (!p?.id && !p?.code) return
    try {
      const r = await api.auditTrail({ entityId: p.code || String(p.id), page: 1, pageSize: 30 })
      const mapped = (r.data?.items || []).map(mapAuditEntryForDrawer).filter(Boolean)
      setAuditEntries(mapped)
      setAuditOpen(true)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  // Popup pickers
  const [picker, setPicker] = useState(null)
  const [ingredientRows, setIngredientRows] = useState([])
  const [ingredientLoading, setIngredientLoading] = useState(false)
  const [quickGroup, setQuickGroup] = useState(false)
  const [qgCode, setQgCode] = useState('')
  const [qgName, setQgName] = useState('')

  const loadLookups = useCallback(async () => {
    const [gRes, pRes, cfRes, chRes] = await Promise.all([
      api.groups().catch(() => ({ data: [] })),
      api.products({}).catch(() => ({ data: [] })),
      api.productCustomFields().catch(() => ({ data: [] })),
      api.syndicationChannels().catch(() => ({ data: [] }))
    ])
    setGroups(gRes.data || [])
    setAllProducts(pRes.data || [])
    setCustomFields(cfRes.data || [])
    setChannels(Array.isArray(chRes.data) ? chRes.data : (chRes.data?.items || []))
  }, [])

  const loadProductData = useCallback(async (targetId) => {
    if (!targetId) {
      setP(EMPTY_PRODUCT())
      setSpecPrices([])
      setBomRollupData(null)
      setReadinessRows([])
      setVersions([])
      setLoading(false)
      return
    }
    setLoading(true)
    try {
      const r = await api.product(targetId)
      const d = r.data
      if (!d) throw new Error('Không tìm thấy hàng hóa.')
      setP({
        ...EMPTY_PRODUCT(),
        ...d,
        groupId: d.groupId ?? '',
        attributes: d.attributes || [],
        bom: d.bom || [],
        units: d.units || [],
        variants: d.variants || []
      })
      const [spRes, rollupRes, verRes, readyRes] = await Promise.all([
        api.specPrices({ specCode: d.code }).catch(() => ({ data: { items: [] } })),
        api.bomRollup(targetId).catch(() => ({ data: null })),
        api.productVersions(targetId).catch(() => ({ data: [] })),
        api.syndicationReadiness({ q: d.code }).catch(() => ({ data: [] }))
      ])
      setSpecPrices(spRes.data?.items || [])
      setBomRollupData(rollupRes.data || null)
      const verList = Array.isArray(verRes.data) ? verRes.data : (verRes.data?.items || verRes.data?.versions || [])
      setVersions(verList)
      const readyList = Array.isArray(readyRes.data) ? readyRes.data : (readyRes.data?.items || readyRes.data?.products || [])
      setReadinessRows(readyList)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => {
    loadLookups()
  }, [loadLookups])

  useEffect(() => {
    loadProductData(isNew ? 0 : numericId)
  }, [isNew, numericId, loadProductData])

  const up = (k, v) => setP(prev => ({ ...prev, [k]: v }))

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

  const imageList = useMemo(() => {
    const raw = p.productImagePathList
    if (Array.isArray(raw)) return raw
    const parsed = parseJsonSafe(raw, null)
    return Array.isArray(parsed) ? parsed : splitMediaUrls(raw)
  }, [p.productImagePathList])
  const fileList = useMemo(() => parseJsonSafe(p.productFilePathList, []), [p.productFilePathList])
  const setImageList = (arr) => up('productImagePathList', JSON.stringify(arr))
  const setFileList = (arr) => up('productFilePathList', JSON.stringify(arr))
  const [bulkImagesText, setBulkImagesText] = useState('')
  const isVideoSrc = (src) => /\.(mp4|webm|mov|m4v)(\?|$)/i.test(String(src || '')) || String(src || '').startsWith('data:video/')
  const isPdfSrc = (src) => /\.pdf(\?|$)/i.test(String(src || '')) || String(src || '').startsWith('data:application/pdf')
  const videoEntry = fileList.find(f => String(f?.type || '').toUpperCase() === 'VIDEO' || isVideoSrc(f?.path))
  const activeVideoUrl = (videoEntry?.path || (isVideoSrc(p.productMnfUrl) ? p.productMnfUrl : '') || p.productMnfUrl || '').trim()
  const setInlineVideoUrl = (url) => {
    const clean = String(url || '').trim()
    up('productMnfUrl', clean)
    const rest = fileList.filter(f => String(f?.type || '').toUpperCase() !== 'VIDEO' && !isVideoSrc(f?.path))
    if (clean) setFileList([...rest, { name: 'Video giới thiệu SP', path: clean, type: 'VIDEO' }])
    else setFileList(rest)
  }
  const pdfEntry = fileList.find(f => String(f?.type || '').toUpperCase() === 'PDF' || isPdfSrc(f?.path))
  const activePdfUrl = (p.productDrawing || pdfEntry?.path || '').trim()
  const setInlinePdfUrl = (url) => {
    const clean = String(url || '').trim()
    up('productDrawing', clean)
    const rest = fileList.filter(f => String(f?.type || '').toUpperCase() !== 'PDF' && !isPdfSrc(f?.path))
    if (clean) setFileList([...rest, { name: 'Catalogue / Tài liệu PDF', path: clean, type: 'PDF' }])
    else setFileList(rest)
  }
  const handleInlineMediaFile = async (kind, file) => {
    if (!file) return
    try {
      const { data } = await api.uploadMediaFile(file, kind === 'image' ? 'Images' : 'Files')
      const url = data.asset.urlPath
      if (kind === 'image') up('imageUrl', url)
      else if (kind === 'video') setInlineVideoUrl(url)
      else if (kind === 'pdf') setInlinePdfUrl(url)
      setMsg({ ok: true, text: `Đã tải tệp ${file.name} lên. Bấm Lưu để gắn vào hồ sơ sản phẩm.` })
    } catch (err) {
      setMsg({ ok: false, text: err.message })
    }
  }

  const bomBuyTotal = useMemo(
    () => (p.bom || []).reduce((s, b) => s + (Number(b.quantity) || 0) * (1 + (Number(b.scrapPct) || 0) / 100) * (Number(b.upBuy) || 0), 0),
    [p.bom]
  )
  const bomSellTotal = useMemo(
    () => (p.bom || []).reduce((s, b) => s + (Number(b.quantity) || 0) * (Number(b.upSell) || 0), 0),
    [p.bom]
  )
  const marginPct = useMemo(() => {
    const sale = Number(p.salePrice) || 0
    const cost = Number(p.costPrice) || 0
    if (sale <= 0) return 0
    return Number((((sale - cost) / sale) * 100).toFixed(1))
  }, [p.salePrice, p.costPrice])

  useVinaPageExport({
    title: isNew ? 'Tạo mới hàng hóa' : `Hồ sơ SKU ${p.productCodeUser || p.code}`,
    onExportExcel: () => api.exportTableExcel({
      title: `Hồ sơ Hàng hóa & Định mức BOM — ${p.productCodeUser || p.code}`,
      subtitle: `${p.name || ''} · Giá bán: ${fmtMoney(p.salePrice)} · BOM: ${(p.bom || []).length} dòng`,
      fileName: `MiniPIM-SKU-${p.productCodeUser || p.code || 'new'}.xlsx`,
      headers: ['Hạng mục', 'Mã / Tên', 'SL / Hệ số', 'ĐVT', 'Giá mua', 'Giá bán', 'Ghi chú'],
      rows: [
        ['Thông tin SKU', `${p.productCodeUser || p.code} — ${p.name}`, 1, p.uom || 'cái', p.costPrice ?? 0, p.salePrice ?? 0, p.approvalStatus || 'Draft'],
        ...(p.units || []).map(u => ['ĐVT quy đổi', u.unitCode, u.valConvert, p.uom, u.upBuy ?? 0, u.upSell ?? 0, u.productLevelSys || 'L2PRD']),
        ...(p.bom || []).map(b => ['Thành phần BOM', `${b.componentCode} — ${b.componentName}`, b.quantity, b.uom || 'cái', b.upBuy ?? 0, b.upSell ?? 0, `Hao hụt ${b.scrapPct || 0}%`]),
        ...(p.variants || []).map(v => ['Biến thể', v.skuCode, v.stockQty ?? 0, `${v.color || ''} / ${v.size || ''}`, v.costPrice ?? 0, v.salePrice ?? 0, 'Variant'])
      ]
    }),
    onExportPdf: () => (!isNew && p.id
      ? api.exportProductSpecPdf(p.id)
      : api.exportTablePdf({
          title: `HỒ SƠ SẢN PHẨM — ${p.productCodeUser || p.code || 'MỚI'}`,
          fileName: `MiniPIM-SKU-${p.productCodeUser || p.code || 'new'}.pdf`,
          headers: ['Trường', 'Giá trị'],
          rows: [
            ['Mã SKU', p.productCodeUser || p.code || '—'],
            ['Tên hàng hóa', p.name || '—'],
            ['ĐVT / VAT', `${p.uom || 'cái'} · ${p.vatRateCode || 'VAT10'}`],
            ['Giá mua / bán', `${fmtMoney(p.costPrice)} / ${fmtMoney(p.salePrice)}`]
          ]
        }))
  }, [p, isNew])

  const searchIngredients = async (kw = '') => {
    setIngredientLoading(true)
    try {
      const r = await api.searchIngredients({ q: kw, excludeProductId: p.id || '' })
      setIngredientRows(r.data || [])
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setIngredientLoading(false)
    }
  }

  const handleSave = async () => {
    setMsg(null)
    if (!(p.productCodeUser || p.code || '').trim() || !(p.name || '').trim()) {
      setMsg({ ok: false, text: 'Vui lòng nhập đầy đủ Mã hàng hóa và Tên hàng hóa.' })
      setTab('general')
      return
    }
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
          quantity: b.quantity === "" || b.quantity == null ? 1 : Number(b.quantity),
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
      const res = await api.saveProduct(payload)
      const savedId = res.data?.id || res.data?.product?.id || p.id
      setMsg({ ok: true, text: isNew ? `Đã tạo mới hàng hóa "${payload.productCodeUser}"!` : `Đã lưu cập nhật hàng hóa "${payload.productCodeUser}"!` })
      if (isNew && savedId) {
        navigate(`/products/${savedId}`, { replace: true })
      } else if (savedId) {
        await loadProductData(savedId)
      }
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setSaving(false)
    }
  }

  const createQuickGroup = async () => {
    if (!qgName.trim()) { setMsg({ ok: false, text: 'Cần nhập tên nhóm mới.' }); return }
    try {
      const res = await api.createGroup({ code: qgCode.trim().toUpperCase(), name: qgName.trim() })
      const gRes = await api.groups()
      setGroups(gRes.data || [])
      up('groupId', res.data.id)
      up('productGrpCode', qgCode.trim().toUpperCase())
      up('group', qgName.trim())
      setQuickGroup(false)
      setQgCode('')
      setQgName('')
      setMsg({ ok: true, text: 'Đã tạo nhóm sản phẩm mới.' })
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const runWorkflow = async (targetStatus) => {
    if (!p.id) return
    try {
      await api.workflowProduct(p.id, { targetStatus, actor: wfActor, note: wfNote })
      setWfNote('')
      setMsg({ ok: true, text: `Đã chuyển trạng thái phê duyệt sang ${targetStatus}!` })
      await loadProductData(p.id)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const generateVariants = async () => {
    if (!p.id) {
      setMsg({ ok: false, text: 'Vui lòng lưu sản phẩm trước khi sinh ma trận biến thể.' })
      return
    }
    const colors = varColors.split(',').map(s => s.trim()).filter(Boolean)
    const sizes = varSizes.split(',').map(s => s.trim()).filter(Boolean)
    try {
      const r = await api.generateVariants(p.id, { colors, sizes, defaultStockQty: 20 })
      setMsg({ ok: true, text: `Đã sinh ${r.data?.added ?? 0} biến thể mới (Tổng ${r.data?.total ?? 0} biến thể).` })
      await loadProductData(p.id)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const deleteVariantRow = async (variantId) => {
    try {
      await api.deleteVariant(variantId)
      await loadProductData(p.id)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const triggerSyndication = async (channelCode) => {
    if (!p.id) return
    setSyncBusy(true)
    try {
      const r = await api.syndicationSync({ productIds: [p.id], channelCode })
      setMsg({ ok: true, text: r.data?.message || `Đã đưa SKU ${p.code} vào hàng đợi đồng bộ kênh ${channelCode}.` })
      await loadProductData(p.id)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setSyncBusy(false)
    }
  }

  const createSnapshot = async () => {
    if (!p.id) return
    try {
      const r = await api.createProductSnapshot(p.id, { note: snapshotNote || 'Chụp phiên bản thủ công', actor: wfActor })
      setSnapshotNote('')
      setMsg({ ok: true, text: r.data?.message || 'Đã lưu snapshot phiên bản mới!' })
      await loadProductData(p.id)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const rollbackVersion = async (versionNo) => {
    if (!p.id || !window.confirm(`Khôi phục sản phẩm về phiên bản v${versionNo}?`)) return
    try {
      const r = await api.rollbackProductVersion(p.id, versionNo)
      setMsg({ ok: true, text: r.data?.message || `Đã khôi phục về phiên bản v${versionNo}!` })
      await loadProductData(p.id)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const scoreVal = p.completeness?.score ?? p.completenessScore ?? 0

  return (
    <div data-testid="product-detail-page">
      {/* Top Action Header Bar */}
      <div className="card" style={{ padding: '14px 18px', marginBottom: 14 }}>
        <div className="toolbar" style={{ marginBottom: 0, gap: 10 }}>
          <button type="button" className="btn ghost sm" onClick={() => navigate('/products')}>
            ← Danh mục Hàng hóa
          </button>
          <img
            src={p.imageUrl || buildProductSvgDataUrl(p.productCodeUser || p.code || 'NEW-SKU', p.name || 'Sản phẩm mới')}
            alt={p.name || p.code || 'SKU'}
            data-zoomable="1"
            onClick={() => openVinaMediaZoom({ src: p.imageUrl || buildProductSvgDataUrl(p.productCodeUser || p.code || 'NEW-SKU', p.name || 'Sản phẩm mới'), title: `${p.productCodeUser || p.code || 'SKU'} — ${p.name || ''}`, kind: 'image' })}
            onError={e => {
              const fallback = buildProductSvgDataUrl(p.productCodeUser || p.code || 'NEW-SKU', p.name || 'Sản phẩm')
              if (e.currentTarget.src !== fallback) e.currentTarget.src = fallback
            }}
            style={{ width: 64, height: 44, objectFit: 'cover', borderRadius: 8, border: '1px solid var(--border)', cursor: 'zoom-in', flexShrink: 0 }}
          />
          <div style={{ minWidth: 0, flex: '1 1 260px' }}>
            <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
              <h1 style={{ margin: 0, fontSize: 19 }}>
                {isNew ? 'Tạo mới hàng hóa (SKU)' : `${p.productCodeUser || p.code} — ${p.name || 'Chi tiết SKU'}`}
              </h1>
              <ProductTypeBadge type={p.productType} />
              <ApprovalStatusBadge status={p.approvalStatus} />
              {!isNew && <CompletenessBadge score={scoreVal} />}
              <ProductStatusBadge status={p.status} />
            </div>
            <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>
              {isNew
                ? 'Không gian soạn thảo toàn trang: Thông tin SKU · Biến thể & ĐVT · Định mức BOM · DAM & Thuộc tính · Đồng bộ kênh'
                : [p.productNameEn, p.group, p.brandName || p.brandCode, p.updatedAt ? `Cập nhật: ${fmtDateTime(p.updatedAt)}` : ''].filter(Boolean).join(' · ')}
            </div>
          </div>
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            {!isNew && p.id > 0 && (
              <>
                <button
                  type="button"
                  className="btn ghost sm"
                  onClick={openProductAuditDiff}
                >
                  Xem Audit Diff
                </button>
                <button
                  type="button"
                  className="btn ghost sm"
                  onClick={() => api.exportProductSpecPdf(p.id).catch(e => setMsg({ ok: false, text: e.message }))}
                >
                  <Icon name="printer" size={14} /> In PDF Thông số &amp; BOM
                </button>
              </>
            )}
            <button type="button" className="btn" disabled={saving || loading} onClick={handleSave}>
              {saving ? 'Đang lưu…' : (isNew ? 'Tạo hàng hóa' : 'Lưu thay đổi')}
            </button>
          </div>
        </div>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {/* Executive Summary Strip */}
      {!loading && (
        <div className="kpi-grid" style={{ marginBottom: 14 }}>
          <div className="kpi">
            <div className="kpi-label">Giá bán niêm yết</div>
            <div className="kpi-val tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(p.salePrice)}</div>
            <div className="kpi-sub"><span>Giá vốn: {fmtMoney(p.costPrice)}</span><span>Biên: <b>{marginPct}%</b></span></div>
          </div>
          <div className="kpi">
            <div className="kpi-label">Biến thể &amp; ĐVT quy đổi</div>
            <div className="kpi-val tnum">{(p.variants || []).length} / {(p.units || []).length}</div>
            <div className="kpi-sub"><span>ĐVT gốc: <b>{p.uom || 'cái'}</b></span><span>Bảng giá: {specPrices.length}</span></div>
          </div>
          <div className="kpi">
            <div className="kpi-label">Cấu trúc BOM &amp; Giá thành</div>
            <div className="kpi-val tnum">{(p.bom || []).length} thành phần</div>
            <div className="kpi-sub"><span>Vốn BOM: {fmtMoney(bomRollupData?.rolledUpCost ?? bomBuyTotal)}</span></div>
          </div>
          <div className="kpi">
            <div className="kpi-label">Độ hoàn thiện &amp; Phiên bản</div>
            <div className="kpi-val tnum">{scoreVal}%</div>
            <div className="kpi-sub"><span>Phiên bản: <b>{versions.length}</b></span><span>Thuộc tính: {(p.attributes || []).length}</span></div>
          </div>
        </div>
      )}

      {/* 5 Full-Width Tabs */}
      <div className="tabs" role="tablist" aria-label="Các phân hệ chi tiết sản phẩm">
        <button type="button" role="tab" aria-selected={tab === 'general'} className={`tab-btn ${tab === 'general' ? 'active' : ''}`} onClick={() => setTab('general')}>
          1. Thông tin &amp; Mô tả
        </button>
        <button type="button" role="tab" aria-selected={tab === 'variants'} className={`tab-btn ${tab === 'variants' ? 'active' : ''}`} onClick={() => setTab('variants')}>
          2. Biến thể &amp; ĐVT quy đổi ({(p.variants || []).length + (p.units || []).length})
        </button>
        <button type="button" role="tab" aria-selected={tab === 'bom'} className={`tab-btn ${tab === 'bom' ? 'active' : ''}`} onClick={() => setTab('bom')}>
          3. Cấu trúc BOM &amp; Giá thành ({(p.bom || []).length})
        </button>
        <button type="button" role="tab" aria-selected={tab === 'media'} className={`tab-btn ${tab === 'media' ? 'active' : ''}`} onClick={() => setTab('media')}>
          4. Ảnh DAM &amp; Thuộc tính ({(p.attributes || []).length})
        </button>
        <button type="button" role="tab" aria-selected={tab === 'syndication'} className={`tab-btn ${tab === 'syndication' ? 'active' : ''}`} onClick={() => setTab('syndication')}>
          5. Đồng bộ Kênh &amp; Lịch sử phiên bản ({versions.length})
        </button>
      </div>

      {loading ? (
        <div className="card muted" style={{ padding: 28, textAlign: 'center' }}>Đang nạp hồ sơ sản phẩm, BOM, biến thể &amp; lịch sử phiên bản…</div>
      ) : (
        <>
          {/* TAB 1: THÔNG TIN & MÔ TẢ */}
          {tab === 'general' && (
            <>
              <div className="card">
                <h2 style={{ marginBottom: 12 }}>Thông tin định danh &amp; Phân loại SKU</h2>
                <div className="form-grid-3">
                  <Field label="Mã hàng hóa (SKU người dùng) *">
                    <input
                      value={p.productCodeUser || ''}
                      onChange={e => {
                        const val = e.target.value
                        setP(prev => ({ ...prev, productCodeUser: val, code: isNew ? val : prev.code }))
                      }}
                      placeholder="VD: PT-TEST-001"
                    />
                  </Field>
                  <Field label="Mã hệ thống (Code)">
                    <input value={p.code || ''} onChange={e => up('code', e.target.value)} disabled={!isNew} placeholder="Tự khớp mã hàng" />
                  </Field>
                  <Field label="Loại hàng hóa *">
                    <select value={p.productType} onChange={e => up('productType', e.target.value)}>
                      <option value="PRODUCT">Hàng hóa (PRODUCT)</option>
                      <option value="SERVICE">Dịch vụ (SERVICE)</option>
                      <option value="COMBO">Combo / Gói (COMBO)</option>
                    </select>
                  </Field>
                </div>

                <div className="form-grid-2" style={{ marginTop: 10 }}>
                  <Field label="Tên hàng hóa (Tiếng Việt) *">
                    <input value={p.name || ''} onChange={e => up('name', e.target.value)} placeholder="Nhập tên sản phẩm…" />
                  </Field>
                  <Field label="Tên tiếng Anh (English Name)">
                    <input value={p.productNameEn || ''} onChange={e => up('productNameEn', e.target.value)} placeholder="English product name…" />
                  </Field>
                </div>

                <div className="form-grid-3" style={{ marginTop: 10 }}>
                  <Field label="Nhóm hàng hóa *">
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

                  <Field label="Nhãn hiệu (Brand)">
                    <div className="input-group">
                      <input value={p.brandCode ? `${p.brandCode}${p.brandName ? ` — ${p.brandName}` : ''}` : ''} readOnly placeholder="Chọn nhãn hiệu…" />
                      <button type="button" className="btn ghost sm" onClick={() => setPicker('brand')}>Chọn…</button>
                    </div>
                  </Field>

                  <Field label="ĐVT cơ bản *">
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
                  <Field label="Giá mua / Giá vốn (VNĐ)"><input type="number" min="0" value={p.costPrice} onChange={e => up('costPrice', e.target.value)} /></Field>
                  <Field label="Giá bán niêm yết (VNĐ)"><input type="number" min="0" value={p.salePrice} onChange={e => up('salePrice', e.target.value)} /></Field>
                  <Field label="Thuế suất VAT">
                    <div className="input-group">
                      <input value={p.vatRateCode || ''} onChange={e => up('vatRateCode', e.target.value)} />
                      <button type="button" className="btn ghost sm" onClick={() => setPicker('vat')}>Chọn…</button>
                    </div>
                  </Field>
                  <Field label="Mã vạch (Barcode)"><input value={p.barcode || ''} onChange={e => up('barcode', e.target.value)} /></Field>
                  <Field label="GTIN (GS1)"><input value={p.gtin || ''} onChange={e => up('gtin', e.target.value)} placeholder="VD: 8930000001234" /></Field>
                </div>

                <div className="form-grid" style={{ marginTop: 10 }}>
                  <Field label="Cấp hệ thống">
                    <select value={p.productLevelSys} onChange={e => up('productLevelSys', e.target.value)}>
                      <option value="ROOTPRD">ROOTPRD (Sản phẩm gốc)</option>
                      <option value="BASEPRD">BASEPRD (Biến thể cơ sở)</option>
                      <option value="L2PRD">L2PRD (ĐVT quy đổi)</option>
                    </select>
                  </Field>
                  <Field label="Mã gốc">
                    <div className="input-group">
                      <input value={p.productCodeRoot || ''} onChange={e => up('productCodeRoot', e.target.value)} placeholder="Mặc định = mã SP" />
                      <button type="button" className="btn ghost sm" onClick={() => setPicker('root')}>Chọn…</button>
                    </div>
                  </Field>
                  <Field label="Tồn tối thiểu"><input type="number" min="0" value={p.qtyMinSt} onChange={e => up('qtyMinSt', e.target.value)} /></Field>
                  <Field label="Tồn tối ưu"><input type="number" min="0" value={p.qtyEffSt} onChange={e => up('qtyEffSt', e.target.value)} /></Field>
                  <Field label="Tồn tối đa"><input type="number" min="0" value={p.qtyMaxSt} onChange={e => up('qtyMaxSt', e.target.value)} /></Field>
                </div>

                <div className="toolbar" style={{ marginTop: 12, marginBottom: 4 }}>
                  <label className={`check-chip ${p.flagSell === '1' ? 'on' : ''}`}>
                    <input type="checkbox" checked={p.flagSell === '1'} onChange={e => up('flagSell', e.target.checked ? '1' : '0')} /> Được bán
                  </label>
                  <label className={`check-chip ${p.flagBuy === '1' ? 'on' : ''}`}>
                    <input type="checkbox" checked={p.flagBuy === '1'} onChange={e => up('flagBuy', e.target.checked ? '1' : '0')} /> Được mua
                  </label>
                  <label className={`check-chip ${p.flagFg === '1' ? 'on' : ''}`}>
                    <input type="checkbox" checked={p.flagFg === '1'} onChange={e => up('flagFg', e.target.checked ? '1' : '0')} /> Thành phẩm
                  </label>
                  <label className={`check-chip ${p.flagActive !== '0' ? 'on' : ''}`}>
                    <input type="checkbox" checked={p.flagActive !== '0'} onChange={e => up('flagActive', e.target.checked ? '1' : '0')} /> Đang kinh doanh
                  </label>
                  <label className={`check-chip ${p.flagSerial === '1' ? 'on' : ''}`}>
                    <input type="checkbox" checked={p.flagSerial === '1'} onChange={e => {
                      const on = e.target.checked
                      setP(prev => ({ ...prev, flagSerial: on ? '1' : '0', flagLot: on ? '0' : prev.flagLot }))
                    }} /> Quản lý Serial
                  </label>
                  <label className={`check-chip ${p.flagLot === '1' ? 'on' : ''}`}>
                    <input type="checkbox" checked={p.flagLot === '1'} onChange={e => {
                      const on = e.target.checked
                      setP(prev => ({ ...prev, flagLot: on ? '1' : '0', flagSerial: on ? '0' : prev.flagSerial }))
                    }} /> Quản lý Lô (LOT)
                  </label>
                </div>
              </div>

              <div className="card">
                <h2 style={{ marginBottom: 12 }}>Thông số Logistics, Xuất xứ &amp; Mô tả chi tiết</h2>
                <div className="form-grid">
                  <Field label="Trọng lượng (gram)"><input type="number" min="0" value={p.weightGram || 0} onChange={e => up('weightGram', e.target.value)} /></Field>
                  <Field label="Chiều dài (cm)"><input type="number" min="0" value={p.lengthCm || 0} onChange={e => up('lengthCm', e.target.value)} /></Field>
                  <Field label="Chiều rộng (cm)"><input type="number" min="0" value={p.widthCm || 0} onChange={e => up('widthCm', e.target.value)} /></Field>
                  <Field label="Chiều cao (cm)"><input type="number" min="0" value={p.heightCm || 0} onChange={e => up('heightCm', e.target.value)} /></Field>
                  <Field label="Xuất xứ"><input value={p.productOrigin || ''} onChange={e => up('productOrigin', e.target.value)} /></Field>
                </div>
                <div className="form-grid-3" style={{ marginTop: 10 }}>
                  <Field label="Tiêu chuẩn kỹ thuật"><input value={p.productStd || ''} onChange={e => up('productStd', e.target.value)} /></Field>
                  <Field label="Hạn sử dụng"><input value={p.productExpiry || ''} onChange={e => up('productExpiry', e.target.value)} /></Field>
                  <Field label="Quy cách đóng gói"><input value={p.productQuyCach || ''} onChange={e => up('productQuyCach', e.target.value)} /></Field>
                </div>
                <div className="form-grid-2" style={{ marginTop: 10 }}>
                  <Field label="Link quy trình sản xuất"><input value={p.productMnfUrl || ''} onChange={e => up('productMnfUrl', e.target.value)} /></Field>
                  <Field label="Mô tả ngắn / Ghi chú nội bộ"><input value={p.description || ''} onChange={e => up('description', e.target.value)} /></Field>
                </div>
                <div className="form-grid-2" style={{ marginTop: 10 }}>
                  <Field label="Giới thiệu sản phẩm (Marketing / E-Commerce)"><textarea rows={3} value={p.productIntro || ''} onChange={e => up('productIntro', e.target.value)} /></Field>
                  <Field label="Hướng dẫn sử dụng &amp; Bảo quản"><textarea rows={3} value={p.productUserGuide || ''} onChange={e => up('productUserGuide', e.target.value)} /></Field>
                </div>
              </div>

              <div className="card">
                <div className="toolbar" style={{ marginBottom: 10 }}>
                  <h2 style={{ margin: 0 }}>Media trực quan sản phẩm (Ảnh, Video &amp; Tài liệu PDF)</h2>
                  <div className="sp" />
                  <button type="button" className="btn ghost sm" onClick={() => setTab('media')}>Mở kho DAM &amp; Bộ sưu tập →</button>
                </div>
                <div className="form-grid-3">
                  <Field label="Ảnh đại diện (URL hoặc tải tệp)">
                    <div style={{ display: 'grid', gap: 6 }}>
                      <input value={p.imageUrl || ''} onChange={e => up('imageUrl', e.target.value)} placeholder="https://... hoặc data:image/..." />
                      <input type="file" accept="image/*" onChange={e => { const f = e.target.files?.[0]; e.target.value = ''; handleInlineMediaFile('image', f) }} />
                      <img
                        src={p.imageUrl || buildProductSvgDataUrl(p.productCodeUser || p.code || 'SKU', p.name || 'Sản phẩm')}
                        alt={p.name || p.code || 'Ảnh sản phẩm'}
                        style={{ width: '100%', maxHeight: 130, objectFit: 'contain', borderRadius: 8, border: '1px solid var(--border)', background: '#f8fafc' }}
                        onError={e => {
                          const fb = buildProductSvgDataUrl(p.productCodeUser || p.code || 'SKU', p.name || 'Sản phẩm')
                          if (e.currentTarget.src !== fb) e.currentTarget.src = fb
                        }}
                      />
                    </div>
                  </Field>
                  <Field label="Video giới thiệu (MP4/WebM URL hoặc tệp)">
                    <div style={{ display: 'grid', gap: 6 }}>
                      <input value={activeVideoUrl} onChange={e => setInlineVideoUrl(e.target.value)} placeholder="https://.../video.mp4 hoặc chọn tệp" />
                      <input type="file" accept="video/mp4,video/webm,video/*" onChange={e => { const f = e.target.files?.[0]; e.target.value = ''; handleInlineMediaFile('video', f) }} />
                      <video
                        controls
                        preload="metadata"
                        src={isVideoSrc(activeVideoUrl) ? activeVideoUrl : undefined}
                        poster={p.imageUrl || buildProductSvgDataUrl(p.productCodeUser || p.code || 'SKU', p.name || 'Sản phẩm')}
                        style={{ width: '100%', maxHeight: 130, borderRadius: 8, background: '#0f172a' }}
                      />
                    </div>
                  </Field>
                  <Field label="Tài liệu PDF / Bản vẽ (URL hoặc tệp)">
                    <div style={{ display: 'grid', gap: 6 }}>
                      <input value={activePdfUrl} onChange={e => setInlinePdfUrl(e.target.value)} placeholder="https://.../catalogue.pdf hoặc chọn tệp" />
                      <input type="file" accept="application/pdf,.pdf" onChange={e => { const f = e.target.files?.[0]; e.target.value = ''; handleInlineMediaFile('pdf', f) }} />
                      <div style={{ padding: 10, borderRadius: 8, border: '1px dashed var(--border)', background: '#f8fafc', fontSize: 12 }}>
                        {activePdfUrl ? (
                          <a href={activePdfUrl} target="_blank" rel="noreferrer" className="btn ghost xs">Mở / Xem PDF đính kèm ↗</a>
                        ) : (
                          <span className="muted">Chưa đính kèm PDF catalogue / thông số.</span>
                        )}
                      </div>
                    </div>
                  </Field>
                </div>
              </div>

              {!isNew && p.id > 0 && (
                <div className="card" style={{ background: 'var(--brand-soft)', borderColor: 'var(--brand-border)' }}>
                  <div className="toolbar" style={{ marginBottom: 10 }}>
                    <div>
                      <h3 style={{ margin: 0 }}>Quy trình Phê duyệt Vòng đời SKU (Maker-Checker)</h3>
                      <div className="muted" style={{ fontSize: 12 }}>
                        Maker: <b>{p.submittedBy || '—'}</b> → Checker: <b>{p.reviewedBy || '—'}</b>
                        {p.approvalNote ? ` · Ghi chú gần nhất: ${p.approvalNote}` : ''}
                      </div>
                    </div>
                    <div className="sp" />
                    <ApprovalStatusBadge status={p.approvalStatus} />
                  </div>
                  <div className="form-grid-2" style={{ marginBottom: 10 }}>
                    <Field label="Người thao tác (Actor)">
                      <input value={wfActor} onChange={e => setWfActor(e.target.value)} placeholder="VD: content.staff / checker.mgr" />
                    </Field>
                    <Field label="Ghi chú duyệt / lý do">
                      <input value={wfNote} onChange={e => setWfNote(e.target.value)} placeholder="Ghi chú chuyển trạng thái…" />
                    </Field>
                  </div>
                  <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                    {p.approvalStatus === 'Draft' && (
                      <button type="button" className="btn sm" onClick={() => runWorkflow('Review')}>Trình duyệt (Review)</button>
                    )}
                    {p.approvalStatus === 'Review' && (
                      <>
                        <button type="button" className="btn sm" onClick={() => runWorkflow('Published')}>Phê duyệt &amp; Phát hành (Published)</button>
                        <button type="button" className="btn warning sm" onClick={() => runWorkflow('Draft')}>Trả về Nháp (Draft)</button>
                      </>
                    )}
                    {p.approvalStatus === 'Published' && (
                      <button type="button" className="btn gray sm" onClick={() => runWorkflow('Archived')}>Lưu trữ (Archived)</button>
                    )}
                    {p.approvalStatus === 'Archived' && (
                      <button type="button" className="btn ghost sm" onClick={() => runWorkflow('Draft')}>Mở lại bản Nháp</button>
                    )}
                  </div>
                </div>
              )}
            </>
          )}

          {/* TAB 2: BIẾN THỂ & ĐVT QUY ĐỔI */}
          {tab === 'variants' && (
            <>
              <div className="card">
                <div className="toolbar" style={{ marginBottom: 10 }}>
                  <div>
                    <h2 style={{ margin: 0 }}>Ma trận Biến thể SKU (Màu sắc × Kích thước) — {(p.variants || []).length} biến thể</h2>
                    <div className="muted" style={{ fontSize: 12 }}>Tự động sinh tổ hợp biến thể con theo 2 trục thuộc tính</div>
                  </div>
                </div>
                <div className="form-grid-3" style={{ marginBottom: 12 }}>
                  <Field label="Trục 1 (Màu sắc, cách dấu phẩy)"><input value={varColors} onChange={e => setVarColors(e.target.value)} /></Field>
                  <Field label="Trục 2 (Kích thước / Đời xe)"><input value={varSizes} onChange={e => setVarSizes(e.target.value)} /></Field>
                  <div style={{ alignSelf: 'flex-end' }}>
                    <button type="button" className="btn sm" disabled={isNew} onClick={generateVariants}>+ Sinh Ma trận Biến thể</button>
                  </div>
                </div>
                <div className="table-wrap">
                  <table>
                    <thead>
                      <tr><th>SKU Biến thể</th><th>Màu sắc</th><th>Kích thước / Quy cách</th><th className="right">Giá bán</th><th className="right">Tồn kho</th><th className="right">Thao tác</th></tr>
                    </thead>
                    <tbody>
                      {(p.variants || []).map(v => (
                        <tr key={v.id}>
                          <td className="mono"><b>{v.skuCode}</b></td>
                          <td>{v.color || '—'}</td>
                          <td>{v.size || '—'}</td>
                          <td className="right tnum" style={{ fontWeight: 600 }}>{fmtMoney(v.salePrice)}</td>
                          <td className="right tnum">{v.stockQty ?? 0}</td>
                          <td className="right">
                            <button type="button" className="btn gray xs" onClick={() => deleteVariantRow(v.id)}>Xóa</button>
                          </td>
                        </tr>
                      ))}
                      {(p.variants || []).length === 0 && (
                        <tr><td colSpan={6} className="muted center" style={{ padding: 18 }}>
                          {isNew ? 'Lưu sản phẩm trước để sinh ma trận biến thể.' : 'Chưa có biến thể. Nhập 2 trục ở trên rồi nhấn "+ Sinh Ma trận Biến thể".'}
                        </td></tr>
                      )}
                    </tbody>
                  </table>
                </div>
              </div>

              <div className="split-2">
                <div className="card">
                  <div className="toolbar" style={{ marginBottom: 8 }}>
                    <h3 style={{ margin: 0 }}>Đơn vị tính quy đổi (ListUnitCode / L2PRD)</h3>
                    <div className="sp" />
                    <button
                      type="button"
                      className="btn ghost sm"
                      disabled={p.flagSerial === '1'}
                      onClick={() => up('units', [...(p.units || []), { unitCode: '', valConvert: 1, upBuy: 0, upSell: 0, flagSell: '1', flagBuy: '1', productLevelSys: 'L2PRD' }])}
                    >
                      + Thêm ĐVT quy đổi
                    </button>
                  </div>
                  {p.flagSerial === '1' && <div className="flash warn">Sản phẩm quản lý Serial không được có đơn vị quy đổi.</div>}
                  <div className="table-wrap">
                    <table>
                      <thead><tr><th>ĐVT phụ</th><th>Hệ số</th><th>Giá mua</th><th>Giá bán</th><th>Bán/Mua</th><th></th></tr></thead>
                      <tbody>
                        {(p.units || []).map((u, idx) => (
                          <tr key={idx}>
                            <td><input value={u.unitCode || ''} onChange={e => up('units', p.units.map((x, j) => j === idx ? { ...x, unitCode: e.target.value } : x))} placeholder="VD: hộp 10" /></td>
                            <td style={{ width: 80 }}><input type="number" min="0.01" step="any" value={u.valConvert} onChange={e => up('units', p.units.map((x, j) => j === idx ? { ...x, valConvert: e.target.value } : x))} /></td>
                            <td style={{ width: 110 }}><input type="number" min="0" value={u.upBuy} onChange={e => up('units', p.units.map((x, j) => j === idx ? { ...x, upBuy: e.target.value } : x))} /></td>
                            <td style={{ width: 110 }}><input type="number" min="0" value={u.upSell} onChange={e => up('units', p.units.map((x, j) => j === idx ? { ...x, upSell: e.target.value } : x))} /></td>
                            <td style={{ whiteSpace: 'nowrap' }}>
                              <label title="Bán"><input type="checkbox" checked={u.flagSell !== '0'} onChange={e => up('units', p.units.map((x, j) => j === idx ? { ...x, flagSell: e.target.checked ? '1' : '0' } : x))} /> B</label>{' '}
                              <label title="Mua"><input type="checkbox" checked={u.flagBuy !== '0'} onChange={e => up('units', p.units.map((x, j) => j === idx ? { ...x, flagBuy: e.target.checked ? '1' : '0' } : x))} /> M</label>
                            </td>
                            <td><button type="button" className="btn gray xs" onClick={() => up('units', p.units.filter((_, j) => j !== idx))}>×</button></td>
                          </tr>
                        ))}
                        {(p.units || []).length === 0 && <tr><td colSpan={6} className="muted center" style={{ padding: 16 }}>Chỉ dùng ĐVT cơ bản ({p.uom}).</td></tr>}
                      </tbody>
                    </table>
                  </div>
                </div>

                <div className="card">
                  <div className="toolbar" style={{ marginBottom: 8 }}>
                    <h3 style={{ margin: 0 }}>Bảng giá theo Quy cách &amp; Khu vực ({specPrices.length})</h3>
                    <div className="sp" />
                    <button type="button" className="btn ghost sm" onClick={() => navigate('/spec-prices')}>Quản trị Bảng giá →</button>
                  </div>
                  <div className="table-wrap">
                    <table>
                      <thead>
                        <tr><th>ĐVT</th><th>Khu vực</th><th>Nhóm KH</th><th className="right">Giá bán</th><th className="right">Chiết khấu</th><th>Trạng thái</th></tr>
                      </thead>
                      <tbody>
                        {specPrices.map(sp => (
                          <tr key={sp.id}>
                            <td><span className="pill">{sp.unitCode}</span></td>
                            <td>{sp.areaCode || 'ALL'}</td>
                            <td>{sp.customerGrpCode || 'ALL'}</td>
                            <td className="right tnum" style={{ fontWeight: 700, color: 'var(--brand)' }}>{fmtMoney(sp.sellPrice)}</td>
                            <td className="right tnum">{fmtMoney(sp.discountVnd)}</td>
                            <td><StatusBadge active={sp.flagActive === '1'} textOn="Áp dụng" textOff="Ngừng" /></td>
                          </tr>
                        ))}
                        {specPrices.length === 0 && (
                          <tr><td colSpan={6} className="muted center" style={{ padding: 16 }}>Chưa có cấu hình giá riêng; sử dụng giá niêm yết gốc {fmtMoney(p.salePrice)}.</td></tr>
                        )}
                      </tbody>
                    </table>
                  </div>
                </div>
              </div>
            </>
          )}

          {/* TAB 3: CẤU TRÚC BOM & GIÁ THÀNH */}
          {tab === 'bom' && (
            <div className="card">
              <div className="toolbar" style={{ marginBottom: 12 }}>
                <div>
                  <h2 style={{ margin: 0 }}>Cấu trúc Định mức BOM &amp; Cuộn Giá thành (Roll-up Cost)</h2>
                  <div className="muted" style={{ fontSize: 12 }}>Combo bắt buộc có ít nhất 1 thành phần và không chứa Combo khác hoặc hàng Serial/LOT.</div>
                </div>
                <div className="sp" />
                <button type="button" className="btn ghost sm" onClick={() => { setPicker('ingredient'); searchIngredients('') }}>+ Chọn từ danh mục SP</button>
                <button type="button" className="btn gray sm" onClick={() => up('bom', [...(p.bom || []), { componentCode: '', componentName: '', quantity: 1, scrapPct: 0, uom: 'cái', upBuy: 0, upSell: 0 }])}>+ Thêm dòng trống</button>
              </div>

              <div className="kpi-grid" style={{ marginBottom: 14 }}>
                <div className="kpi">
                  <div className="kpi-label">Tổng giá vốn BOM (gồm hao hụt)</div>
                  <div className="kpi-val tnum">{fmtMoney(bomRollupData?.rolledUpCost ?? bomBuyTotal)}</div>
                </div>
                <div className="kpi">
                  <div className="kpi-label">Tổng giá bán thành phần BOM</div>
                  <div className="kpi-val tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(bomSellTotal)}</div>
                </div>
                <div className="kpi">
                  <div className="kpi-label">Giá bán niêm yết SKU</div>
                  <div className="kpi-val tnum">{fmtMoney(p.salePrice)}</div>
                </div>
                <div className="kpi">
                  <div className="kpi-label">Chênh lệch / Lợi nhuận gộp BOM</div>
                  <div className="kpi-val tnum" style={{ color: (Number(p.salePrice) - bomBuyTotal) >= 0 ? 'var(--ok)' : 'var(--err)' }}>
                    {fmtMoney((Number(p.salePrice) || 0) - bomBuyTotal)}
                  </div>
                </div>
              </div>

              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Mã thành phần</th>
                      <th>Tên thành phần</th>
                      <th style={{ width: 85 }}>Số lượng</th>
                      <th style={{ width: 80 }}>Hao hụt %</th>
                      <th style={{ width: 85 }}>ĐVT</th>
                      <th className="right">Đơn giá mua</th>
                      <th className="right">Đơn giá bán</th>
                      <th className="right">Thành tiền bán</th>
                      <th style={{ width: 42 }}></th>
                    </tr>
                  </thead>
                  <tbody>
                    {(p.bom || []).map((b, idx) => (
                      <tr key={idx}>
                        <td><input value={b.componentCode || ''} onChange={e => up('bom', p.bom.map((x, j) => j === idx ? { ...x, componentCode: e.target.value } : x))} placeholder="Mã SP" /></td>
                        <td><input value={b.componentName || ''} onChange={e => up('bom', p.bom.map((x, j) => j === idx ? { ...x, componentName: e.target.value } : x))} placeholder="Tên thành phần" /></td>
                        <td><input type="number" min="0.01" step="any" value={b.quantity} onChange={e => up('bom', p.bom.map((x, j) => j === idx ? { ...x, quantity: e.target.value } : x))} /></td>
                        <td><input type="number" min="0" step="0.5" value={b.scrapPct || 0} onChange={e => up('bom', p.bom.map((x, j) => j === idx ? { ...x, scrapPct: e.target.value } : x))} /></td>
                        <td><input value={b.uom || ''} onChange={e => up('bom', p.bom.map((x, j) => j === idx ? { ...x, uom: e.target.value } : x))} /></td>
                        <td><input type="number" min="0" value={b.upBuy || 0} onChange={e => up('bom', p.bom.map((x, j) => j === idx ? { ...x, upBuy: e.target.value } : x))} /></td>
                        <td><input type="number" min="0" value={b.upSell || 0} onChange={e => up('bom', p.bom.map((x, j) => j === idx ? { ...x, upSell: e.target.value } : x))} /></td>
                        <td className="right tnum" style={{ fontWeight: 600 }}>{fmtMoney((Number(b.quantity) || 0) * (Number(b.upSell) || 0))}</td>
                        <td><button type="button" className="btn gray xs" onClick={() => up('bom', p.bom.filter((_, j) => j !== idx))}>×</button></td>
                      </tr>
                    ))}
                    {(p.bom || []).length === 0 && (
                      <tr><td colSpan={9} className="muted center" style={{ padding: 20 }}>Chưa có thành phần BOM. Nhấn "+ Chọn từ danh mục SP" để thêm nguyên liệu / sản phẩm con.</td></tr>
                    )}
                  </tbody>
                  {(p.bom || []).length > 0 && (
                    <tfoot>
                      <tr>
                        <th colSpan={5} className="right">Tổng cộng BOM</th>
                        <th className="right tnum">{fmtMoney(bomBuyTotal)}</th>
                        <th></th>
                        <th className="right tnum">{fmtMoney(bomSellTotal)}</th>
                        <th></th>
                      </tr>
                    </tfoot>
                  )}
                </table>
              </div>
            </div>
          )}

          {/* TAB 4: ẢNH DAM & THUỘC TÍNH */}
          {tab === 'media' && (
            <>
              <div className="split-2">
                <div className="card">
                  <div className="toolbar" style={{ marginBottom: 8 }}>
                    <h3 style={{ margin: 0 }}>Ảnh đại diện &amp; Bộ sưu tập DAM (tối đa 5)</h3>
                    <div className="sp" />
                    <button type="button" className="btn ghost sm" disabled={imageList.length >= 5} onClick={() => setPicker('media_images')}>+ Chọn từ DAM</button>
                    <button type="button" className="btn gray sm" disabled={imageList.length >= 5} onClick={() => setImageList([...imageList, ''])}>+ URL</button>
                  </div>
                  <VinaImageUploader
                    label="Tải ảnh đại diện (lưu trực tiếp DAM)"
                    value={p.imageUrl || ''}
                    onChange={url => up('imageUrl', url)}
                    uploadEndpoint="/api/v1/media/upload"
                    ownerType="product"
                    ownerId={p.code || ''}
                  />
                  <Field label="Ảnh đại diện chính (URL)">
                    <div className="input-group">
                      <input value={p.imageUrl || ''} onChange={e => up('imageUrl', e.target.value)} placeholder="URL ảnh đại diện sản phẩm…" />
                      <button type="button" className="btn ghost sm" onClick={() => setPicker('media_thumb')}>Chọn Media…</button>
                    </div>
                  </Field>
                  {p.imageUrl && (
                    <div style={{ marginTop: 10 }}>
                      <img
                        src={p.imageUrl}
                        alt={p.name || p.code}
                        data-zoomable="1"
                        onClick={() => openVinaMediaZoom({ src: p.imageUrl, title: `${p.code} — ${p.name}`, kind: 'image' })}
                        style={{ maxHeight: 150, borderRadius: 10, border: '1px solid var(--border)', cursor: 'zoom-in', objectFit: 'contain' }}
                      />
                    </div>
                  )}
                  <div style={{ marginTop: 10 }}>
                    {imageList.map((url, idx) => (
                      <div className="input-group" key={idx} style={{ marginTop: 6 }}>
                        <input value={url} onChange={e => setImageList(imageList.map((u, j) => j === idx ? e.target.value : u))} placeholder={`URL ảnh #${idx + 1}`} />
                        <button type="button" className="btn gray sm" onClick={() => setImageList(imageList.filter((_, j) => j !== idx))}>×</button>
                      </div>
                    ))}
                  </div>
                  <div style={{ marginTop: 10 }}>
                    <Field label="Dán nhiều URL ảnh (cách nhau bởi xuống dòng, dấu ; hoặc , — an toàn với data: URL)">
                      <div style={{ display: 'grid', gap: 6 }}>
                        <textarea
                          rows={2}
                          value={bulkImagesText}
                          onChange={e => setBulkImagesText(e.target.value)}
                          placeholder="https://... hoặc data:image/svg+xml;base64,..."
                        />
                        <div className="row" style={{ gap: 6 }}>
                          <button
                            type="button"
                            className="btn ghost sm"
                            onClick={() => {
                              const parsed = splitMediaUrls(bulkImagesText)
                              if (parsed.length === 0) return
                              setImageList(Array.from(new Set([...imageList.filter(Boolean), ...parsed])).slice(0, 5))
                              setBulkImagesText('')
                            }}
                          >
                            + Nạp danh sách URL ảnh
                          </button>
                        </div>
                      </div>
                    </Field>
                  </div>
                </div>

                <div className="card">
                  <div className="toolbar" style={{ marginBottom: 8 }}>
                    <h3 style={{ margin: 0 }}>Video, Bản vẽ kỹ thuật &amp; Tài liệu PDF Catalogue</h3>
                    <div className="sp" />
                    <button type="button" className="btn ghost sm" onClick={() => setPicker('media_files')}>+ Chọn từ DAM</button>
                    <button type="button" className="btn gray sm" onClick={() => setFileList([...fileList, { name: '', path: '', type: 'PDF' }])}>+ Tệp</button>
                  </div>
                  <Field label="Video giới thiệu sản phẩm (URL hoặc tải tệp MP4/WebM)">
                    <div style={{ display: 'grid', gap: 6 }}>
                      <input value={activeVideoUrl} onChange={e => setInlineVideoUrl(e.target.value)} placeholder="URL video MP4/WebM…" />
                      <input type="file" accept="video/mp4,video/webm,video/*" onChange={e => { const f = e.target.files?.[0]; e.target.value = ''; handleInlineMediaFile('video', f) }} />
                      <video
                        controls
                        preload="metadata"
                        src={isVideoSrc(activeVideoUrl) ? activeVideoUrl : undefined}
                        poster={p.imageUrl || buildProductSvgDataUrl(p.productCodeUser || p.code || 'SKU', p.name || 'Sản phẩm')}
                        style={{ width: '100%', maxHeight: 160, borderRadius: 8, background: '#0f172a' }}
                      />
                    </div>
                  </Field>
                  <Field label="Bản vẽ kỹ thuật / Tài liệu PDF (URL hoặc tải PDF)">
                    <div style={{ display: 'grid', gap: 6 }}>
                      <div className="input-group">
                        <input value={activePdfUrl} onChange={e => setInlinePdfUrl(e.target.value)} placeholder="URL bản vẽ CAD / PDF…" />
                        <button type="button" className="btn ghost sm" onClick={() => setPicker('media_drawing')}>Media…</button>
                      </div>
                      <input type="file" accept="application/pdf,.pdf" onChange={e => { const f = e.target.files?.[0]; e.target.value = ''; handleInlineMediaFile('pdf', f) }} />
                    </div>
                  </Field>
                  {fileList.map((f, idx) => (
                    <div className="row" key={idx} style={{ marginTop: 8 }}>
                      <input value={f.name || ''} onChange={e => setFileList(fileList.map((x, j) => j === idx ? { ...x, name: e.target.value } : x))} placeholder="Tên tài liệu" />
                      <input value={f.path || ''} onChange={e => setFileList(fileList.map((x, j) => j === idx ? { ...x, path: e.target.value } : x))} placeholder="Đường dẫn URL" />
                      <button type="button" className="btn gray sm" style={{ flex: 'none' }} onClick={() => setFileList(fileList.filter((_, j) => j !== idx))}>×</button>
                    </div>
                  ))}
                  {fileList.length === 0 && <p className="muted" style={{ marginTop: 10 }}>Chưa có tệp đính kèm / Catalogue.</p>}
                </div>
              </div>

              <div className="split-2">
                <div className="card">
                  <div className="toolbar" style={{ marginBottom: 8 }}>
                    <h3 style={{ margin: 0 }}>Thuộc tính kỹ thuật ({(p.attributes || []).length})</h3>
                    <div className="sp" />
                    <button type="button" className="btn ghost sm" onClick={() => up('attributes', [...(p.attributes || []), { name: '', value: '' }])}>+ Thêm thuộc tính</button>
                  </div>
                  <div className="table-wrap">
                    <table>
                      <thead><tr><th>Tên thuộc tính</th><th>Giá trị</th><th style={{ width: 42 }}></th></tr></thead>
                      <tbody>
                        {(p.attributes || []).map((a, idx) => (
                          <tr key={idx}>
                            <td><input value={a.name || ''} onChange={e => up('attributes', p.attributes.map((x, j) => j === idx ? { ...x, name: e.target.value } : x))} placeholder="VD: Chất liệu, Điện áp…" /></td>
                            <td><input value={a.value || ''} onChange={e => up('attributes', p.attributes.map((x, j) => j === idx ? { ...x, value: e.target.value } : x))} placeholder="VD: Ceramic, 12V…" /></td>
                            <td><button type="button" className="btn gray xs" onClick={() => up('attributes', p.attributes.filter((_, j) => j !== idx))}>×</button></td>
                          </tr>
                        ))}
                        {(p.attributes || []).length === 0 && <tr><td colSpan={3} className="muted center" style={{ padding: 16 }}>Chưa có thuộc tính kỹ thuật động.</td></tr>}
                      </tbody>
                    </table>
                  </div>
                </div>

                <div className="card">
                  <h3 style={{ marginBottom: 10 }}>5 Trường mở rộng theo cấu hình (Product Custom Fields)</h3>
                  <div style={{ display: 'grid', gap: 10 }}>
                    {[1, 2, 3, 4, 5].map(n => (
                      <Field key={n} label={customFieldMap[`CustomField${n}`] || `Trường mở rộng ${n}`}>
                        <input value={p[`customField${n}`] || ''} onChange={e => up(`customField${n}`, e.target.value)} />
                      </Field>
                    ))}
                  </div>
                </div>
              </div>
            </>
          )}

          {/* TAB 5: ĐỒNG BỘ KÊNH & LỊCH SỬ PHIÊN BẢN */}
          {tab === 'syndication' && (
            <div className="split-2">
              <div className="card">
                <div className="toolbar" style={{ marginBottom: 10 }}>
                  <div>
                    <h3 style={{ margin: 0 }}>Độ sẵn sàng &amp; Đồng bộ Kênh bán (Syndication)</h3>
                    <div className="muted" style={{ fontSize: 12 }}>Kiểm tra tiêu chuẩn đẩy dữ liệu sang Shopee, TikTok Shop, Website, Đại lý</div>
                  </div>
                </div>
                {isNew ? (
                  <p className="muted">Vui lòng lưu sản phẩm trước để kiểm tra độ sẵn sàng đồng bộ kênh bán.</p>
                ) : (
                  <>
                    <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginBottom: 12 }}>
                      {(channels.length > 0 ? channels : [{ code: 'SHOPEE', name: 'Shopee VN' }, { code: 'TIKTOK', name: 'TikTok Shop' }, { code: 'WEB', name: 'Website B2C' }]).map(ch => (
                        <button
                          key={ch.code || ch.channelCode}
                          type="button"
                          className="btn ghost sm"
                          disabled={syncBusy}
                          onClick={() => triggerSyndication(ch.code || ch.channelCode)}
                        >
                          Đồng bộ {ch.name || ch.code || ch.channelCode} →
                        </button>
                      ))}
                    </div>
                    <div className="table-wrap">
                      <table>
                        <thead><tr><th>Kênh bán</th><th className="right">Điểm sẵn sàng</th><th>Trạng thái</th><th>Thiếu hụt</th></tr></thead>
                        <tbody>
                          {readinessRows.map((r, i) => (
                            <tr key={i}>
                              <td><b>{r.channelName || r.channelCode || r.channel || 'Kênh mặc định'}</b></td>
                              <td className="right tnum"><b>{r.readinessScore ?? r.score ?? scoreVal}%</b></td>
                              <td><StatusBadge active={r.isReady ?? ((r.readinessScore ?? scoreVal) >= 80)} textOn="Sẵn sàng" textOff="Cần bổ sung" /></td>
                              <td className="muted" style={{ fontSize: 12 }}>{Array.isArray(r.missingFields) ? (r.missingFields.join(', ') || 'Đầy đủ') : (r.missing || '—')}</td>
                            </tr>
                          ))}
                          {readinessRows.length === 0 && (
                            <tr><td colSpan={4} className="muted center" style={{ padding: 16 }}>Độ hoàn thiện hồ sơ hiện tại: <b>{scoreVal}%</b>. Chọn kênh phía trên để đẩy Outbox đồng bộ.</td></tr>
                          )}
                        </tbody>
                      </table>
                    </div>
                  </>
                )}
              </div>

              <div className="card">
                <div className="toolbar" style={{ marginBottom: 10 }}>
                  <div>
                    <h3 style={{ margin: 0 }}>Lịch sử Phiên bản &amp; Rollback ({versions.length})</h3>
                    <div className="muted" style={{ fontSize: 12 }}>Lưu vết thay đổi giá, mô tả, BOM và khôi phục tức thời</div>
                  </div>
                  <div className="sp" />
                  {!isNew && (
                    <button type="button" className="btn ghost xs" onClick={openProductAuditDiff}>
                      Xem Audit Diff
                    </button>
                  )}
                </div>
                {!isNew && (
                  <div className="row" style={{ marginBottom: 12, alignItems: 'flex-end' }}>
                    <Field label="Ghi chú chụp Snapshot phiên bản mới">
                      <input value={snapshotNote} onChange={e => setSnapshotNote(e.target.value)} placeholder="VD: Chốt giá bán Q4/2026…" />
                    </Field>
                    <button type="button" className="btn sm" onClick={createSnapshot}>+ Chụp Snapshot</button>
                  </div>
                )}
                <div className="table-wrap">
                  <table>
                    <thead><tr><th>Phiên bản</th><th>Thời gian</th><th>Người lưu</th><th>Ghi chú</th><th className="right">Thao tác</th></tr></thead>
                    <tbody>
                      {versions.map((v, i) => (
                        <tr key={v.id || v.versionNo || i}>
                          <td className="mono"><b>v{v.versionNo ?? (versions.length - i)}</b></td>
                          <td className="muted" style={{ fontSize: 12 }}>{fmtDateTime(v.createdAt || v.createdAtUtc)}</td>
                          <td>{v.createdBy || v.actor || 'system'}</td>
                          <td>{v.note || v.changeSummary || 'Snapshot tự động'}</td>
                          <td className="right">
                            <button type="button" className="btn ghost xs" onClick={() => rollbackVersion(v.versionNo)}>Khôi phục</button>
                          </td>
                        </tr>
                      ))}
                      {versions.length === 0 && (
                        <tr><td colSpan={5} className="muted center" style={{ padding: 16 }}>Chưa có snapshot phiên bản nào. Nhấn "+ Chụp Snapshot" để tạo mốc khôi phục.</td></tr>
                      )}
                    </tbody>
                  </table>
                </div>
              </div>
            </div>
          )}
        </>
      )}

      {/* Popup Pickers */}
      {picker === 'group' && (
        <PopupPickerModal
          title="Chọn Nhóm hàng hóa"
          rows={groups}
          rowKey={r => r.id}
          columns={[{ label: 'Mã nhóm', key: 'code', mono: true }, { label: 'Tên nhóm hàng hóa', key: 'name' }]}
          onPick={g => { setP(prev => ({ ...prev, groupId: g.id, productGrpCode: g.code, group: g.name })); setPicker(null) }}
          onClose={() => setPicker(null)}
        />
      )}
      {picker === 'brand' && (
        <PopupPickerModal
          title="Chọn Nhãn hiệu (Brand)"
          rows={MASTER_BRANDS}
          rowKey={r => r.code}
          columns={[{ label: 'Mã nhãn hiệu', key: 'code', mono: true }, { label: 'Tên nhãn hiệu', key: 'name' }]}
          onPick={b => { setP(prev => ({ ...prev, brandCode: b.code, brandName: b.name })); setPicker(null) }}
          onClose={() => setPicker(null)}
        />
      )}
      {picker === 'uom' && (
        <PopupPickerModal
          title="Chọn Đơn vị tính"
          rows={MASTER_UOMS}
          rowKey={r => r.code}
          columns={[{ label: 'Mã ĐVT', key: 'code', mono: true }, { label: 'Mô tả', key: 'name' }]}
          onPick={u => { up('uom', u.code); setPicker(null) }}
          onClose={() => setPicker(null)}
        />
      )}
      {picker === 'vat' && (
        <PopupPickerModal
          title="Chọn Thuế suất VAT"
          rows={MASTER_VAT_RATES}
          rowKey={r => r.code}
          columns={[{ label: 'Mã thuế', key: 'code', mono: true }, { label: 'Mô tả', key: 'name' }]}
          onPick={v => { up('vatRateCode', v.code); setPicker(null) }}
          onClose={() => setPicker(null)}
        />
      )}
      {picker === 'root' && (
        <PopupPickerModal
          title="Chọn Sản phẩm gốc"
          rows={allProducts}
          rowKey={r => r.code}
          columns={[{ label: 'Mã hàng', key: 'code', mono: true }, { label: 'Tên hàng hóa', key: 'name' }, { label: 'Cấp', key: 'productLevelSys' }]}
          onPick={rp => { setP(prev => ({ ...prev, productCodeRoot: rp.code, productCodeBase: prev.productCodeBase || rp.code })); setPicker(null) }}
          onClose={() => setPicker(null)}
        />
      )}
      {picker === 'ingredient' && (
        <PopupPickerModal
          title="Tìm & Chọn hàng hóa thành phần BOM"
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
                  scrapPct: 0,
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

      <MediaPickerModal open={picker === 'media_thumb'} resourceType="Images" title="Chọn ảnh đại diện chính" onPick={a => { up('imageUrl', a.urlPath); setPicker(null) }} onClose={() => setPicker(null)} />
      <MediaPickerModal open={picker === 'media_drawing'} resourceType="Images" title="Chọn bản vẽ kỹ thuật" onPick={a => { up('productDrawing', a.urlPath); setPicker(null) }} onClose={() => setPicker(null)} />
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

      <VinaAuditDiffDrawer
        open={auditOpen}
        onClose={() => setAuditOpen(false)}
        title={`Nhật ký thay đổi SKU: ${p.productCodeUser || p.code || ''}`}
        subtitle={p.name || 'Chi tiết Field Diff sản phẩm & BOM'}
        entries={auditEntries}
        fieldLabels={PIM_AUDIT_FIELD_LABELS}
      />
    </div>
  )
}
