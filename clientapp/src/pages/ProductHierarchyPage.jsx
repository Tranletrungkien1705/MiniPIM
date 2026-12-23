import React, { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api, buildProductSvgDataUrl, fmtMoney, mapAuditEntryForDrawer, PIM_AUDIT_FIELD_LABELS } from '../api'
import { DetailDrawer, Field, Flash, Modal, PopupPickerModal, ProductTypeBadge } from '../components/UiKit'
import { useVinaPageExport, VinaAuditDiffDrawer } from '../vinacore-ui/index.js'

const HIERARCHY_TABS = ['tree', 'bom', 'other']

export default function ProductHierarchyPage() {
  const [searchParams, setSearchParams] = useSearchParams()
  const urlTab = searchParams.get('tab')
  const [tab, setTabState] = useState(() => (HIERARCHY_TABS.includes(urlTab) ? urlTab : 'tree')) // tree | bom | other

  useEffect(() => {
    if (urlTab && HIERARCHY_TABS.includes(urlTab) && urlTab !== tab) {
      setTabState(urlTab)
    }
  }, [urlTab])

  const setTab = (next) => {
    setTabState(next)
    setSearchParams({ tab: next }, { replace: true })
  }
  const [msg, setMsg] = useState(null)

  // Tab 1: LoadData Hierarchy
  const [prcode, setPrcode] = useState('')
  const [treeItems, setTreeItems] = useState([])
  const [unitModalProd, setUnitModalProd] = useState(null)
  const [unitForm, setUnitForm] = useState({ unitCode: '', valConvert: 1, upBuy: 0, upSell: 0, flagSell: '1', flagBuy: '1' })

  // Tab 2: BOM Editor & GetBOM Lookup
  const [allProds, setAllProds] = useState([])
  const [selectedBomProdId, setSelectedBomProdId] = useState('')
  const [bomInfo, setBomInfo] = useState(null)
  const [bomRows, setBomRows] = useState([])
  const [ingPickerOpen, setIngPickerOpen] = useState(false)
  const [ingRows, setIngRows] = useState([])
  const [detailNode, setDetailNode] = useState(null) // { kind: 'tree'|'unit'|'bom', item }
  const [bomLookupKw, setBomLookupKw] = useState('')
  const [bomLookupData, setBomLookupData] = useState([])

  // Tab 3: OtherInfo
  const [selectedOtherProdId, setSelectedOtherProdId] = useState('')
  const [otherInfo, setOtherInfo] = useState(null)
  const [auditState, setAuditState] = useState({ open: false, title: '', subtitle: '', entries: [] })

  const openBomAuditDiff = async () => {
    if (!selectedBomProdId) return
    const prod = allProds.find(x => String(x.id) === String(selectedBomProdId))
    try {
      const r = await api.auditTrail({ entityType: 'BomLine', entityId: prod?.code || String(selectedBomProdId), page: 1, pageSize: 25 })
      setAuditState({
        open: true,
        title: `Audit Diff BOM: ${prod?.productCodeUser || prod?.code || selectedBomProdId}`,
        subtitle: prod?.name || 'Lịch sử thay đổi định mức thành phần BOM',
        entries: (r.data?.items || []).map(mapAuditEntryForDrawer).filter(Boolean)
      })
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const loadHierarchy = async (code = prcode) => {
    try {
      const r = await api.loadProductHierarchy(code)
      setTreeItems(r.data?.lstPrdBase || [])
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const loadAllProds = async () => {
    try {
      const r = await api.products()
      const raw = r?.data ?? r?.items ?? r
      const list = Array.isArray(raw)
        ? raw
        : (Array.isArray(raw?.items) ? raw.items : (Array.isArray(raw?.data) ? raw.data : []))
      setAllProds(list)
      if (list.length > 0) {
        const combo = list.find(x => x.productType === 'COMBO') || list[0]
        setSelectedBomProdId(String(combo.id))
        setSelectedOtherProdId(String(list[0].id))
      }
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  useEffect(() => { loadHierarchy(''); loadAllProds() }, [])

  useEffect(() => {
    if (!selectedBomProdId) return
    api.getBom(selectedBomProdId)
      .then(r => { setBomInfo(r.data); setBomRows(r.data?.items || []) })
      .catch(e => setMsg({ ok: false, text: e.message }))
  }, [selectedBomProdId])

  useEffect(() => {
    if (!selectedOtherProdId) return
    api.getOtherInfo(selectedOtherProdId)
      .then(r => setOtherInfo(r.data))
      .catch(e => setMsg({ ok: false, text: e.message }))
  }, [selectedOtherProdId])

  const addUnit = async () => {
    if (!unitModalProd) return
    try {
      await api.addProductUnit(unitModalProd.id, {
        ...unitForm,
        valConvert: Number(unitForm.valConvert) || 1,
        upBuy: Number(unitForm.upBuy) || 0,
        upSell: Number(unitForm.upSell) || 0
      })
      setMsg({ ok: true, text: `Đã thêm ĐVT quy đổi "${unitForm.unitCode}" cho ${unitModalProd.productCodeUser}!` })
      setUnitModalProd(null)
      setUnitForm({ unitCode: '', valConvert: 1, upBuy: 0, upSell: 0, flagSell: '1', flagBuy: '1' })
      loadHierarchy()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const deleteUnit = async (prodId, unitId) => {
    try {
      await api.deleteProductUnit(prodId, unitId)
      setMsg({ ok: true, text: 'Đã xóa ĐVT quy đổi!' })
      loadHierarchy()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const saveBom = async () => {
    try {
      const r = await api.saveBom(selectedBomProdId, bomRows.map(b => ({
        componentCode: b.componentCode || b.productCode,
        componentCodeUser: b.productCodeUser || b.componentCode,
        componentName: b.componentName || b.productName,
        quantity: (b.qty ?? b.quantity ?? "") === "" ? 1 : Number(b.qty ?? b.quantity),
        scrapPct: Number(b.scrapPct) || 0,
        uom: b.uom || 'cái',
        upBuy: Number(b.upBuy) || 0,
        upSell: Number(b.upSell) || 0
      })))
      setBomInfo(r.data)
      setBomRows(r.data?.items || [])
      setMsg({ ok: !r.data?.marginErosionAlert, warn: !!r.data?.marginErosionAlert, text: r.data?.message || 'Đã lưu định mức BOM!' })
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const runBomLookup = async () => {
    try {
      const r = await api.bomLookup(bomLookupKw)
      setBomLookupData(r.data?.data || [])
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const saveOtherInfo = async () => {
    if (!otherInfo) return
    try {
      const r = await api.updateOtherInfo(selectedOtherProdId, {
        productNameEn: otherInfo.productNameEn,
        productStd: otherInfo.productStd,
        flagSerial: otherInfo.flagSerial,
        flagLot: otherInfo.flagLot,
        productOrigin: otherInfo.productOrigin,
        productExpiry: otherInfo.productExpiry,
        productQuyCach: otherInfo.productQuyCach,
        productMnfUrl: otherInfo.productMnfUrl,
        productIntro: otherInfo.productIntro,
        productUserGuide: otherInfo.productUserGuide,
        productDrawing: otherInfo.productDrawing
      })
      setOtherInfo(r.data.otherInfo)
      setMsg({ ok: true, text: r.data?.message || 'Đã cập nhật thông tin khác!' })
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  useVinaPageExport(
    tab === 'tree'
      ? {
          title: 'Cây Phân cấp Sản phẩm & ĐVT Quy đổi (L2PRD)',
          onExportExcel: () => {
            const flat = []
            treeItems.forEach(base => {
              flat.push([base.productCodeUser, base.productName, base.productDelType || 'ROOT/BASE', base.unitCode, base.valConvert, base.upBuy, base.upSell])
              ;(base.level2 || []).forEach(l2 => {
                flat.push([`↳ ${l2.productCodeUser}`, l2.productName, 'L2PRD (Quy đổi)', l2.unitCode, l2.valConvert, l2.upBuy, l2.upSell])
              })
            })
            return api.exportTableExcel({
              title: 'Cây Phân cấp Sản phẩm & ĐVT Quy đổi',
              fileName: 'MiniPIM-Hierarchy-L2PRD.xlsx',
              headers: ['Mã hàng', 'Tên hàng hóa / Quy đổi', 'Cấp hệ thống', 'ĐVT', 'Hệ số', 'Giá mua', 'Giá bán'],
              rows: flat
            })
          },
          onExportPdf: () => {
            const flat = []
            treeItems.forEach(base => {
              flat.push([base.productCodeUser, base.productName, base.productDelType || 'ROOT/BASE', base.unitCode, String(base.valConvert), fmtMoney(base.upBuy), fmtMoney(base.upSell)])
              ;(base.level2 || []).forEach(l2 => {
                flat.push([`-> ${l2.productCodeUser}`, l2.productName, 'L2PRD', l2.unitCode, String(l2.valConvert), fmtMoney(l2.upBuy), fmtMoney(l2.upSell)])
              })
            })
            return api.exportTablePdf({
              title: 'CÂY PHÂN CẤP SẢN PHẨM & ĐƠN VỊ TÍNH QUY ĐỔI',
              fileName: 'MiniPIM-Hierarchy-L2PRD.pdf',
              headers: ['Mã hàng', 'Tên hàng hóa / Quy đổi', 'Cấp', 'ĐVT', 'Hệ số', 'Giá mua', 'Giá bán'],
              rows: flat
            })
          }
        }
      : tab === 'bom'
        ? {
            title: `Định mức BOM — ${bomInfo?.productCodeUser || ''}`,
            onExportExcel: () => api.exportTableExcel({
              title: `Định mức BOM & Thành phần — ${bomInfo?.productCodeUser || 'SP'} (${bomInfo?.productName || ''})`,
              fileName: `MiniPIM-BOM-${bomInfo?.productCodeUser || 'SP'}.xlsx`,
              headers: ['Mã thành phần', 'Tên thành phần', 'SL', 'Hao hụt %', 'ĐVT', 'Giá mua', 'Giá bán', 'Thành tiền bán'],
              rows: bomRows.length > 0
                ? bomRows.map(b => [b.componentCode || b.productCode, b.componentName || b.productName, Number(b.qty ?? b.quantity) || 0, Number(b.scrapPct) || 0, b.uom || 'cái', Number(b.upBuy) || 0, Number(b.upSell) || 0, (Number(b.qty ?? b.quantity) || 0) * (Number(b.upSell) || 0)])
                : [[bomInfo?.productCodeUser || '—', 'Chưa cấu hình thành phần BOM', 0, 0, '—', 0, 0, 0]]
            }),
            onExportPdf: () => api.exportTablePdf({
              title: `ĐỊNH MỨC BOM THÀNH PHẦN — ${bomInfo?.productCodeUser || 'SP'}`,
              fileName: `MiniPIM-BOM-${bomInfo?.productCodeUser || 'SP'}.pdf`,
              headers: ['Mã TP', 'Tên thành phần', 'SL', 'Hao hụt %', 'ĐVT', 'Thành tiền bán'],
              rows: bomRows.length > 0
                ? bomRows.map(b => [b.componentCode || b.productCode, b.componentName || b.productName, String(b.qty ?? b.quantity ?? 0), `${b.scrapPct ?? 0}%`, b.uom || 'cái', fmtMoney((Number(b.qty ?? b.quantity) || 0) * (Number(b.upSell) || 0))])
                : [[bomInfo?.productCodeUser || '—', 'Chưa có dòng BOM', '0', '0%', '—', '0 ₫']]
            })
          }
        : {
            title: 'Thông số Kỹ thuật & Thông tin khác SP',
            onExportExcel: () => {
              const p = allProds.find(x => String(x.id) === String(selectedOtherProdId))
              const infoRows = [
                ['Mã sản phẩm', p?.code || '—'],
                ['Tên hàng hóa', p?.name || '—'],
                ['Tên tiếng Anh', otherInfo?.productNameEn || '—'],
                ['Xuất xứ', otherInfo?.productOrigin || '—'],
                ['Tiêu chuẩn chất lượng', otherInfo?.productStd || '—'],
                ['Quản lý Serial / LOT', otherInfo?.flagSerial === '1' ? 'Serial' : otherInfo?.flagLot === '1' ? 'LOT' : 'Không'],
                ['Hạn sử dụng / Bảo hành', otherInfo?.productExpiry || '—'],
                ['Quy cách đóng gói', otherInfo?.productQuyCach || '—'],
                ['Link nhà sản xuất', otherInfo?.productMnfUrl || '—'],
                ['Hướng dẫn sử dụng', otherInfo?.productUserGuide || '—']
              ]
              return api.exportTableExcel({
                title: `Thông số Kỹ thuật SP — ${p?.code || ''}`,
                fileName: `MiniPIM-TechSpec-${p?.code || 'SP'}.xlsx`,
                headers: ['Thuộc tính', 'Giá trị'],
                rows: infoRows
              })
            },
            onExportPdf: () => {
              const p = allProds.find(x => String(x.id) === String(selectedOtherProdId))
              const infoRows = [
                ['Mã sản phẩm', p?.code || '—'],
                ['Tên hàng hóa', p?.name || '—'],
                ['Tên tiếng Anh', otherInfo?.productNameEn || '—'],
                ['Xuất xứ', otherInfo?.productOrigin || '—'],
                ['Tiêu chuẩn chất lượng', otherInfo?.productStd || '—'],
                ['Quản lý Serial / LOT', otherInfo?.flagSerial === '1' ? 'Serial' : otherInfo?.flagLot === '1' ? 'LOT' : 'Không'],
                ['Quy cách đóng gói', otherInfo?.productQuyCach || '—']
              ]
              return api.exportTablePdf({
                title: `THÔNG SỐ KỸ THUẬT SẢN PHẨM — ${p?.code || ''}`,
                fileName: `MiniPIM-TechSpec-${p?.code || 'SP'}.pdf`,
                headers: ['Thuộc tính', 'Giá trị'],
                rows: infoRows
              })
            }
          },
    [tab, treeItems, bomInfo, bomRows, allProds, selectedOtherProdId, otherInfo]
  )

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Cấu trúc Phân cấp, BOM &amp; Kỹ thuật SP</h1>
          <div className="muted" style={{ fontSize: 12 }}>Quản lý cây phân cấp sản phẩm, đơn vị quy đổi, định mức BOM thành phần và thông số kỹ thuật</div>
        </div>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="tabs">
        <button className={`tab-btn ${tab === 'tree' ? 'active' : ''}`} onClick={() => setTab('tree')}>1. Cây phân cấp &amp; ĐVT quy đổi</button>
        <button className={`tab-btn ${tab === 'bom' ? 'active' : ''}`} onClick={() => setTab('bom')}>2. Định mức BOM &amp; Tra cứu</button>
        <button className={`tab-btn ${tab === 'other' ? 'active' : ''}`} onClick={() => setTab('other')}>3. Thông tin khác &amp; Kỹ thuật</button>
      </div>

      {tab === 'tree' && (
        <>
          <div className="card">
            <div className="toolbar" style={{ marginBottom: 0 }}>
              <input
                style={{ maxWidth: 320 }}
                placeholder="Lọc theo mã sản phẩm gốc (VD: PT-LOC-DAU)…"
                value={prcode}
                onChange={e => setPrcode(e.target.value)}
                onKeyDown={e => e.key === 'Enter' && loadHierarchy(prcode)}
              />
              <button className="btn sm" onClick={() => loadHierarchy(prcode)}>Tải cây phân cấp</button>
              <button className="btn gray sm" onClick={() => { setPrcode(''); loadHierarchy('') }}>Tất cả</button>
            </div>
          </div>

          <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Mã hàng</th>
                    <th>Tên hàng hóa / Quy đổi</th>
                    <th>Cấp hệ thống</th>
                    <th>ĐVT</th>
                    <th className="right">Hệ số</th>
                    <th className="right">Giá mua</th>
                    <th className="right">Giá bán</th>
                    <th className="right">Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {treeItems.map(base => (
                    <React.Fragment key={base.id}>
                      <tr className="tr-click" style={{ background: '#f8fafc', fontWeight: 600 }} onClick={() => setDetailNode({ kind: 'tree', item: base })}>
                        <td className="mono">{base.productCodeUser}</td>
                        <td>
                          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                            <img
                              src={base.imageUrl || buildProductSvgDataUrl(base.productCodeUser, base.productName)}
                              alt={base.productName}
                              style={{ width: 38, height: 26, objectFit: 'cover', borderRadius: 5, border: '1px solid var(--border)', flexShrink: 0 }}
                              onError={e => {
                                const fb = buildProductSvgDataUrl(base.productCodeUser, base.productName)
                                if (e.currentTarget.src !== fb) e.currentTarget.src = fb
                              }}
                            />
                            <div>
                              <span>{base.productName}</span>
                              <span className="muted" style={{ fontSize: 11.5, marginLeft: 8 }}>Root: {base.productCodeRoot}</span>
                            </div>
                          </div>
                        </td>
                        <td><span className="badge primary">{base.productDelType}</span></td>
                        <td>{base.unitCode}</td>
                        <td className="right">{base.valConvert}</td>
                        <td className="right">{fmtMoney(base.upBuy)}</td>
                        <td className="right">{fmtMoney(base.upSell)}</td>
                        <td className="right" onClick={e => e.stopPropagation()}>
                          <button className="btn ghost sm" onClick={() => setUnitModalProd(base)}>+ ĐVT quy đổi</button>
                        </td>
                      </tr>
                      {(base.level2 || []).map(l2 => (
                        <tr key={`u-${l2.id}`} className="tr-click" onClick={() => setDetailNode({ kind: 'unit', item: l2, parent: base })}>
                          <td className="mono" style={{ paddingLeft: 26 }}>↳ {l2.productCodeUser}</td>
                          <td style={{ paddingLeft: 26 }}>{l2.productName}</td>
                          <td><span className="badge soft">ĐVT quy đổi</span></td>
                          <td>{l2.unitCode}</td>
                          <td className="right">{l2.valConvert}</td>
                          <td className="right">{fmtMoney(l2.upBuy)}</td>
                          <td className="right">{fmtMoney(l2.upSell)}</td>
                          <td className="right" onClick={e => e.stopPropagation()}>
                            <button className="btn gray sm" onClick={() => deleteUnit(base.id, l2.id)}>Xóa ĐVT</button>
                          </td>
                        </tr>
                      ))}
                    </React.Fragment>
                  ))}
                  {treeItems.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 20 }}>Không có dữ liệu phân cấp.</td></tr>}
                </tbody>
              </table>
            </div>
          </div>
        </>
      )}

      {tab === 'bom' && (
        <div className="split-2">
          <div className="card">
            <div className="toolbar">
              <Field label="Chọn sản phẩm cấu hình BOM">
                <select value={selectedBomProdId} onChange={e => setSelectedBomProdId(e.target.value)}>
                  <option value="">-- Chọn sản phẩm --</option>
                  {allProds.map(x => <option key={x.id} value={x.id}>{x.productCodeUser || x.code} — {x.name} ({x.productType})</option>)}
                </select>
              </Field>
              <div style={{ flex: 'none', alignSelf: 'flex-end', display: 'flex', gap: 6, flexWrap: 'wrap' }}>
                <button type="button" className="btn ghost sm" onClick={openBomAuditDiff} disabled={!selectedBomProdId}>Xem Audit Diff</button>
                <button className="btn ghost sm" onClick={async () => {
                  setIngPickerOpen(true)
                  const r = await api.searchIngredients({ excludeProductId: selectedBomProdId })
                  setIngRows(r.data || [])
                }}>+ Chọn thành phần</button>
                <button className="btn sm" onClick={saveBom}>Lưu BOM</button>
              </div>
            </div>

            {bomInfo && (
              <div style={{ marginBottom: 10 }} className="row">
                <span className="pill">Mã: <b>{bomInfo.productCodeUser}</b></span>
                <ProductTypeBadge type={bomInfo.productType} />
                <span className="pill">Giá thành Roll-up: <b>{fmtMoney(bomInfo.rolledUpCost ?? bomInfo.totalBuyAmount)}</b></span>
                <span className="pill">Biên LN: <b>{bomInfo.marginPct ?? 0}%</b></span>
                {bomInfo.maxDepth > 1 && <span className="badge info">BOM {bomInfo.maxDepth} cấp</span>}
                {bomInfo.marginErosionAlert && <span className="badge danger">Cảnh báo Xói mòn Biên</span>}
              </div>
            )}

            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã TP</th><th>Tên thành phần</th><th>SL</th><th>Hao hụt %</th><th>ĐVT</th><th className="right">TT Bán</th><th></th></tr></thead>
                <tbody>
                  {bomRows.map((b, idx) => (
                    <tr key={idx} className="tr-click" onClick={() => setDetailNode({ kind: 'bom', item: b })}>
                      <td className="mono">{b.componentCode || b.productCode}</td>
                      <td>{b.componentName || b.productName}</td>
                      <td style={{ width: 80 }} onClick={e => e.stopPropagation()}>
                        <input
                          type="number"
                          min="0.01"
                          step="any"
                          value={b.qty ?? b.quantity ?? 1}
                          onChange={e => setBomRows(bomRows.map((x, j) => j === idx ? { ...x, qty: e.target.value, quantity: e.target.value } : x))}
                        />
                      </td>
                      <td style={{ width: 70 }} onClick={e => e.stopPropagation()}>
                        <input
                          type="number"
                          min="0"
                          step="0.5"
                          value={b.scrapPct ?? 0}
                          onChange={e => setBomRows(bomRows.map((x, j) => j === idx ? { ...x, scrapPct: e.target.value } : x))}
                        />
                      </td>
                      <td>{b.uom}</td>
                      <td className="right">{fmtMoney((Number(b.qty ?? b.quantity) || 0) * (Number(b.upSell) || 0))}</td>
                      <td onClick={e => e.stopPropagation()}><button className="btn gray sm" onClick={() => setBomRows(bomRows.filter((_, j) => j !== idx))}>×</button></td>
                    </tr>
                  ))}
                  {bomRows.length === 0 && <tr><td colSpan={7} className="muted center">Sản phẩm chưa có dòng BOM.</td></tr>}
                </tbody>
              </table>
            </div>
            {(bomInfo?.breakdown || []).length > 0 && (
              <div style={{ marginTop: 12 }}>
                <div className="section-h">Phân rã BOM đa cấp &amp; Giá thành Roll-up (tính cả hao hụt)</div>
                <div className="table-wrap">
                  <table>
                    <thead><tr><th>Cấp</th><th>Cha</th><th>Thành phần</th><th className="right">SL hiệu dụng</th><th className="right">Giá thành Roll-up</th></tr></thead>
                    <tbody>
                      {bomInfo.breakdown.map((n, idx) => (
                        <tr key={idx}>
                          <td><span className="pill">L{n.level}</span></td>
                          <td className="mono">{n.parentCode}</td>
                          <td><b>{n.componentCode}</b> — {n.componentName}</td>
                          <td className="right tnum">{n.effectiveQty} {n.uom}</td>
                          <td className="right tnum">{fmtMoney(n.rolledUpCost)}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>
            )}
          </div>

          <div className="card">
            <h2>Tra cứu nhanh định mức BOM</h2>
            <div className="toolbar">
              <input placeholder="Nhập mã hoặc tên SP (VD: COMBO-BD1)…" value={bomLookupKw} onChange={e => setBomLookupKw(e.target.value)} onKeyDown={e => e.key === 'Enter' && runBomLookup()} />
              <button className="btn sm" onClick={runBomLookup}>Tra cứu BOM</button>
            </div>
            {bomLookupData.map(item => (
              <div key={item.id} className="card" style={{ background: '#f8fafc', padding: 12, marginBottom: 10 }}>
                <div className="row">
                  <b>{item.productCodeUser} — {item.productName}</b>
                  <span className="pill" style={{ flex: 'none' }}>{item.bomCount} thành phần · Bán: {fmtMoney(item.totalSellAmount)}</span>
                </div>
                {item.lstPrdBom?.length > 0 && (
                  <div className="table-wrap" style={{ marginTop: 8 }}>
                    <table>
                      <thead><tr><th>Mã</th><th>Tên</th><th className="right">SL</th><th className="right">TT Bán</th></tr></thead>
                      <tbody>
                        {item.lstPrdBom.map((l, idx) => (
                          <tr key={idx} className="tr-click" onClick={() => setDetailNode({ kind: 'bom', item: l })}><td className="mono">{l.productCodeUser}</td><td>{l.productName}</td><td className="right">{l.qty} {l.uom}</td><td className="right">{fmtMoney(l.amountSell)}</td></tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
              </div>
            ))}
            {bomLookupData.length === 0 && <p className="muted">Nhập từ khóa và bấm "Tra cứu BOM" để xem thành phần.</p>}
          </div>
        </div>
      )}

      {tab === 'other' && (
        <div className="card">
          <div className="toolbar">
            <Field label="Chọn hàng hóa">
              <select value={selectedOtherProdId} onChange={e => setSelectedOtherProdId(e.target.value)}>
                <option value="">-- Chọn sản phẩm --</option>
                {allProds.map(x => <option key={x.id} value={x.id}>{x.productCodeUser || x.code} — {x.name}</option>)}
              </select>
            </Field>
            <div style={{ flex: 'none', alignSelf: 'flex-end' }}>
              <button className="btn" onClick={saveOtherInfo} disabled={!otherInfo}>Lưu thông tin khác</button>
            </div>
          </div>

          {otherInfo && (
            <>
              <div className="toolbar" style={{ marginBottom: 10 }}>
                <label className={`check-chip ${otherInfo.flagSerial === '1' ? 'on' : ''}`}>
                  <input type="checkbox" checked={otherInfo.flagSerial === '1'} onChange={e => setOtherInfo(prev => ({ ...prev, flagSerial: e.target.checked ? '1' : '0', flagLot: e.target.checked ? '0' : prev.flagLot }))} /> Quản lý Serial
                </label>
                <label className={`check-chip ${otherInfo.flagLot === '1' ? 'on' : ''}`}>
                  <input type="checkbox" checked={otherInfo.flagLot === '1'} onChange={e => setOtherInfo(prev => ({ ...prev, flagLot: e.target.checked ? '1' : '0', flagSerial: e.target.checked ? '0' : prev.flagSerial }))} /> Quản lý Lô (LOT)
                </label>
              </div>
              <div className="form-grid-3">
                <Field label="Tên tiếng Anh"><input value={otherInfo.productNameEn || ''} onChange={e => setOtherInfo({ ...otherInfo, productNameEn: e.target.value })} /></Field>
                <Field label="Xuất xứ"><input value={otherInfo.productOrigin || ''} onChange={e => setOtherInfo({ ...otherInfo, productOrigin: e.target.value })} /></Field>
                <Field label="Tiêu chuẩn chất lượng"><input value={otherInfo.productStd || ''} onChange={e => setOtherInfo({ ...otherInfo, productStd: e.target.value })} /></Field>
                <Field label="Hạn sử dụng"><input value={otherInfo.productExpiry || ''} onChange={e => setOtherInfo({ ...otherInfo, productExpiry: e.target.value })} /></Field>
                <Field label="Quy cách đóng gói"><input value={otherInfo.productQuyCach || ''} onChange={e => setOtherInfo({ ...otherInfo, productQuyCach: e.target.value })} /></Field>
                <Field label="Link / Video quy trình SX">
                  <div style={{ display: 'grid', gap: 6 }}>
                    <input value={otherInfo.productMnfUrl || ''} onChange={e => setOtherInfo({ ...otherInfo, productMnfUrl: e.target.value })} placeholder="https://... hoặc chọn tệp MP4/WebM" />
                    <input
                      type="file"
                      accept="video/mp4,video/webm,video/*"
                      onChange={async e => {
                        const file = e.target.files?.[0]
                        if (!file) return
                        try {
                          const { data } = await api.uploadMediaFile(file, 'Files')
                          setOtherInfo(prev => ({ ...prev, productMnfUrl: data.asset.urlPath }))
                        } catch (err) {
                          setMsg({ ok: false, text: err?.message || 'Không tải được tệp video lên.' })
                        }
                        e.target.value = ''
                      }}
                    />
                  </div>
                </Field>
              </div>
              <div className="form-grid-3" style={{ marginTop: 10 }}>
                <Field label="Giới thiệu chi tiết"><textarea rows={3} value={otherInfo.productIntro || ''} onChange={e => setOtherInfo({ ...otherInfo, productIntro: e.target.value })} /></Field>
                <Field label="Hướng dẫn sử dụng"><textarea rows={3} value={otherInfo.productUserGuide || ''} onChange={e => setOtherInfo({ ...otherInfo, productUserGuide: e.target.value })} /></Field>
                <Field label="Bản vẽ kỹ thuật / PDF">
                  <div style={{ display: 'grid', gap: 6 }}>
                    <textarea rows={2} value={otherInfo.productDrawing || ''} onChange={e => setOtherInfo({ ...otherInfo, productDrawing: e.target.value })} placeholder="URL bản vẽ CAD hoặc tài liệu PDF…" />
                    <input
                      type="file"
                      accept="application/pdf,.pdf,image/*"
                      onChange={async e => {
                        const file = e.target.files?.[0]
                        if (!file) return
                        try {
                          const { data } = await api.uploadMediaFile(file, 'Files')
                          setOtherInfo(prev => ({ ...prev, productDrawing: data.asset.urlPath }))
                        } catch (err) {
                          setMsg({ ok: false, text: err?.message || 'Không tải được tệp tài liệu lên.' })
                        }
                        e.target.value = ''
                      }}
                    />
                  </div>
                </Field>
              </div>
              {(() => {
                const selProd = allProds.find(x => String(x.id) === String(selectedOtherProdId))
                const thumbSrc = selProd?.imageUrl || buildProductSvgDataUrl(selProd?.code || 'SKU', selProd?.name || 'Sản phẩm')
                const hasVideo = /\.(mp4|webm|mov)(\?|$)/i.test(String(otherInfo.productMnfUrl || '')) || String(otherInfo.productMnfUrl || '').startsWith('data:video/')
                const hasPdf = /\.pdf(\?|$)/i.test(String(otherInfo.productDrawing || '')) || String(otherInfo.productDrawing || '').startsWith('data:application/pdf')
                return (
                  <div style={{ marginTop: 12, padding: 12, borderRadius: 10, border: '1px solid var(--border)', background: '#f8fafc', display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 12, alignItems: 'center' }}>
                    <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
                      <img src={thumbSrc} alt={selProd?.name || 'SKU'} style={{ width: 88, height: 58, objectFit: 'cover', borderRadius: 8, border: '1px solid var(--border)' }} />
                      <div>
                        <div className="mono" style={{ fontWeight: 700, fontSize: 12 }}>{selProd?.code || '—'}</div>
                        <div style={{ fontSize: 12.5, fontWeight: 600 }}>{selProd?.name || '—'}</div>
                        {hasPdf && <a href={otherInfo.productDrawing} target="_blank" rel="noreferrer" className="btn ghost xs" style={{ marginTop: 4 }}>Mở PDF kỹ thuật</a>}
                      </div>
                    </div>
                    <div>
                      <div className="muted" style={{ fontSize: 11.5, marginBottom: 4 }}>Xem trước Video sản phẩm / quy trình</div>
                      <video
                        controls
                        preload="metadata"
                        src={hasVideo ? otherInfo.productMnfUrl : undefined}
                        poster={thumbSrc}
                        style={{ width: '100%', maxHeight: 150, borderRadius: 8, background: '#0f172a' }}
                      />
                    </div>
                  </div>
                )
              })()}
            </>
          )}
        </div>
      )}

      {unitModalProd && (
        <Modal
          title={`Thêm ĐVT quy đổi cho: ${unitModalProd.productCodeUser}`}
          onClose={() => setUnitModalProd(null)}
          footer={
            <>
              <button className="btn gray" onClick={() => setUnitModalProd(null)}>Hủy</button>
              <button className="btn" onClick={addUnit}>Thêm ĐVT</button>
            </>
          }
        >
          <div className="form-grid-2">
            <Field label="Tên ĐVT quy đổi *"><input value={unitForm.unitCode} onChange={e => setUnitForm({ ...unitForm, unitCode: e.target.value })} placeholder="VD: thùng 24 cái" /></Field>
            <Field label="Hệ số quy đổi *"><input type="number" min="0.01" step="any" value={unitForm.valConvert} onChange={e => setUnitForm({ ...unitForm, valConvert: e.target.value })} /></Field>
            <Field label="Giá mua"><input type="number" min="0" value={unitForm.upBuy} onChange={e => setUnitForm({ ...unitForm, upBuy: e.target.value })} /></Field>
            <Field label="Giá bán"><input type="number" min="0" value={unitForm.upSell} onChange={e => setUnitForm({ ...unitForm, upSell: e.target.value })} /></Field>
          </div>
        </Modal>
      )}

      {ingPickerOpen && (
        <PopupPickerModal
          title="Chọn hàng hóa thành phần BOM"
          rows={ingRows}
          multi
          selectedKeys={bomRows.map(b => b.componentCode || b.productCode)}
          rowKey={r => r.productCode}
          onSearch={async kw => {
            const r = await api.searchIngredients({ q: kw, excludeProductId: selectedBomProdId })
            setIngRows(r.data || [])
          }}
          columns={[
            { label: 'Mã hàng', key: 'productCodeUser', mono: true },
            { label: 'Tên hàng hóa', key: 'productName' },
            { label: 'ĐVT', key: 'unitCode' },
            { label: 'Giá bán', right: true, render: r => fmtMoney(r.upSell) }
          ]}
          onPickMany={chosen => {
            const map = new Map(bomRows.map(b => [b.componentCode || b.productCode, b]))
            chosen.forEach(c => {
              if (!map.has(c.productCode)) {
                map.set(c.productCode, {
                  componentCode: c.productCode,
                  productCode: c.productCode,
                  productCodeUser: c.productCodeUser,
                  componentName: c.productName,
                  productName: c.productName,
                  qty: 1,
                  quantity: 1,
                  uom: c.unitCode,
                  upBuy: c.upBuy,
                  upSell: c.upSell
                })
              }
            })
            setBomRows(Array.from(map.values()))
            setIngPickerOpen(false)
          }}
          onClose={() => setIngPickerOpen(false)}
        />
      )}
      <DetailDrawer
        open={!!detailNode}
        title={detailNode ? `${detailNode.item.productCodeUser || detailNode.item.componentCode || detailNode.item.productCode} — ${detailNode.item.productName || detailNode.item.componentName}` : ''}
        subtitle={detailNode?.kind === 'bom' ? 'Chi tiết thành phần định mức BOM' : detailNode?.kind === 'unit' ? `Đơn vị tính quy đổi của ${detailNode.parent?.productName || ''}` : 'Thông tin nút phân cấp sản phẩm'}
        onClose={() => setDetailNode(null)}
        footer={detailNode && (
          <>
            <button className="btn gray" onClick={() => setDetailNode(null)}>Đóng</button>
            {detailNode.kind === 'tree' && (
              <button className="btn" onClick={() => { const it = detailNode.item; setDetailNode(null); setUnitModalProd(it) }}>+ Thêm ĐVT quy đổi</button>
            )}
          </>
        )}
      >
        {detailNode && (
          <div className="dl">
            <div className="dl-item"><span className="k">Mã hàng / Thành phần</span><span className="v mono">{detailNode.item.productCodeUser || detailNode.item.componentCode || detailNode.item.productCode}</span></div>
            <div className="dl-item"><span className="k">Tên hiển thị</span><span className="v">{detailNode.item.productName || detailNode.item.componentName}</span></div>
            <div className="dl-item"><span className="k">Đơn vị tính</span><span className="v">{detailNode.item.unitCode || detailNode.item.uom || '—'}</span></div>
            {detailNode.kind === 'bom' ? (
              <>
                <div className="dl-item"><span className="k">Số lượng định mức</span><span className="v tnum">{detailNode.item.qty ?? detailNode.item.quantity ?? 1}</span></div>
                <div className="dl-item"><span className="k">Đơn giá mua</span><span className="v tnum">{fmtMoney(detailNode.item.upBuy)}</span></div>
                <div className="dl-item"><span className="k">Đơn giá bán</span><span className="v tnum">{fmtMoney(detailNode.item.upSell)}</span></div>
                <div className="dl-item"><span className="k">Thành tiền bán</span><span className="v tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(detailNode.item.amountSell ?? ((Number(detailNode.item.qty ?? detailNode.item.quantity) || 0) * (Number(detailNode.item.upSell) || 0)))}</span></div>
              </>
            ) : (
              <>
                <div className="dl-item"><span className="k">Cấp phân loại</span><span className="v">{detailNode.item.productDelType || 'ĐVT quy đổi'}</span></div>
                <div className="dl-item"><span className="k">Hệ số quy đổi</span><span className="v tnum">×{detailNode.item.valConvert ?? 1}</span></div>
                <div className="dl-item"><span className="k">Giá mua</span><span className="v tnum">{fmtMoney(detailNode.item.upBuy)}</span></div>
                <div className="dl-item"><span className="k">Giá bán</span><span className="v tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(detailNode.item.upSell)}</span></div>
                {detailNode.kind === 'tree' && (
                  <div className="dl-item"><span className="k">Số ĐVT quy đổi</span><span className="v tnum">{(detailNode.item.level2 || []).length}</span></div>
                )}
              </>
            )}
          </div>
        )}
      </DetailDrawer>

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
