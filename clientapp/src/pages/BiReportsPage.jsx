import React, { useEffect, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api, fmtDateTime, fmtMoney } from '../api'
import { ApprovalStatusBadge, CompletenessBadge, DetailDrawer, Field, Flash, Modal, Pagination } from '../components/UiKit'
import { EnterpriseBarChart, EnterpriseDonutChart, Icon } from '../components/EnterprisePrimitives'
import { useVinaPageExport } from '../vinacore-ui/index.js'

const REPORT_TABS = ['completeness', 'bom_margin', 'price_gov', 'syndication', 'dam_compliance']

export default function BiReportsPage() {
  const [searchParams, setSearchParams] = useSearchParams()
  const urlTab = searchParams.get('tab')
  const [tab, setTabState] = useState(() => (REPORT_TABS.includes(urlTab) ? urlTab : 'completeness'))
  const [bi, setBi] = useState(null)
  const [readiness, setReadiness] = useState(null)
  const [outbox, setOutbox] = useState([])
  const [loading, setLoading] = useState(true)
  const [msg, setMsg] = useState(null)

  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [selectedChannels, setSelectedChannels] = useState(['Shopee', 'TikTokShop', 'Website', 'MiniDMS', 'QinvoiceLite'])
  const [syncing, setSyncing] = useState(false)
  const [channelConfigs, setChannelConfigs] = useState([])
  const [inspectRow, setInspectRow] = useState(null)
  const [bomTreeModal, setBomTreeModal] = useState(null)

  const setTab = (next) => {
    setTabState(next)
    setPage(1)
    setSearchParams({ tab: next }, { replace: true })
  }

  useEffect(() => {
    const next = REPORT_TABS.includes(urlTab) ? urlTab : 'completeness'
    setTabState((prev) => (prev === next ? prev : next))
    setPage(1)
  }, [urlTab])

  const loadAll = async () => {
    setLoading(true)
    try {
      const [biRes, rdRes, obRes, chRes] = await Promise.all([
        api.pimBiReport(),
        api.syndicationReadiness(),
        api.syndicationOutbox({ limit: 50 }),
        api.syndicationChannels().catch(() => ({ data: { items: [] } }))
      ])
      setBi(biRes.data)
      setReadiness(rdRes.data)
      setOutbox(obRes.data?.items || [])
      setChannelConfigs(chRes?.data?.items || [])
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setLoading(false)
    }
  }

  useEffect(() => { loadAll() }, [])

  const kw = q.trim().toLowerCase()
  const skuRows = useMemo(() => {
    const list = bi?.skuRows || []
    if (!kw) return list
    return list.filter(r =>
      r.code.toLowerCase().includes(kw) ||
      r.name.toLowerCase().includes(kw) ||
      (r.groupName || '').toLowerCase().includes(kw))
  }, [bi, kw])

  const priceRows = useMemo(() => {
    const list = bi?.priceGovernance || []
    if (!kw) return list
    return list.filter(r =>
      r.specCode.toLowerCase().includes(kw) ||
      (r.specName || '').toLowerCase().includes(kw) ||
      (r.areaCode || '').toLowerCase().includes(kw))
  }, [bi, kw])

  const readinessRows = useMemo(() => {
    const list = readiness?.items || []
    if (!kw) return list
    return list.filter(r =>
      r.code.toLowerCase().includes(kw) ||
      r.name.toLowerCase().includes(kw))
  }, [readiness, kw])

  const pagedSkus = useMemo(() => skuRows.slice((page - 1) * pageSize, page * pageSize), [skuRows, page, pageSize])
  const pagedPrices = useMemo(() => priceRows.slice((page - 1) * pageSize, page * pageSize), [priceRows, page, pageSize])
  const pagedReadiness = useMemo(() => readinessRows.slice((page - 1) * pageSize, page * pageSize), [readinessRows, page, pageSize])

  const groupChartData = useMemo(() => {
    const palette = ['#059669', '#0284c7', '#10b981', '#d97706', '#6366f1', '#0f766e', '#14b8a6']
    return (bi?.byGroup || []).slice(0, 8).map((g, i) => ({
      label: g.groupName,
      value: Math.round(g.avgCompleteness),
      color: palette[i % palette.length]
    }))
  }, [bi])

  const approvalSlices = useMemo(() => {
    const colorMap = { Published: '#059669', Review: '#d97706', Draft: '#64748b', Archived: '#dc2626' }
    return (bi?.byApproval || []).map(x => ({
      label: x.status,
      value: x.count,
      color: colorMap[x.status] || '#0284c7'
    }))
  }, [bi])

  const toggleChannel = (ch) => {
    setSelectedChannels(prev => prev.includes(ch) ? prev.filter(x => x !== ch) : [...prev, ch])
  }

  const runOutboxSync = async () => {
    if (selectedChannels.length === 0) {
      setMsg({ warn: true, text: 'Chọn ít nhất 1 kênh phân phối để đẩy Outbox.' })
      return
    }
    setSyncing(true)
    try {
      const r = await api.syndicationSync({ channels: selectedChannels, actor: 'channel.ops' })
      setMsg({ ok: true, text: r.data?.message || 'Đã đồng bộ Outbox đa kênh!' })
      await loadAll()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setSyncing(false)
    }
  }

  const retryOutbox = async (jobId) => {
    try {
      const r = await api.retryOutboxJob(jobId)
      setMsg({ ok: r.data?.ok, warn: !r.data?.ok, text: r.data?.message })
      await loadAll()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const openBomTree = async (skuRow) => {
    try {
      const r = await api.bomRollup(skuRow.id)
      setBomTreeModal({ sku: skuRow, rollup: r.data })
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const buildBiExportSpec = () => {
    if (tab === 'price_gov') {
      return {
        title: 'BÁO CÁO QUẢN TRỊ BẢNG GIÁ & RỦI RO BIÊN LỢI NHUẬN',
        subtitle: `Tổng cấu hình: ${priceRows.length}  |  Dưới giá vốn: ${bi?.kpis?.belowCostPriceCount ?? 0}  |  Sắp hết hạn: ${bi?.kpis?.expiringSoonPriceCount ?? 0}`,
        fileName: 'MiniPIM-BI-SpecPrice-Governance',
        headers: ['Mã SKU', 'Tên hàng hóa', 'ĐVT', 'Khu vực', 'Nhóm KH', 'Giá vốn', 'Giá bán', 'Chiết khấu', 'Giá sau CK', 'Biên LN %', 'Hiệu lực', 'Cảnh báo'],
        rows: priceRows.map(p => [
          p.specCode, p.specName || '', p.unitCode, p.areaCode || 'ALL', p.customerGrpCode || 'ALL',
          p.buyPrice, p.sellPrice, p.discountVnd, p.netSell, `${p.marginPct}%`,
          `${p.effectDTimeStart || '—'} → ${p.effectDTimeEnd || '—'}`,
          p.belowCost ? 'Bán dưới vốn' : p.isExpired ? 'Hết hạn' : p.isExpiringSoon ? 'Sắp hết hạn' : 'Hợp lệ'
        ])
      }
    }
    if (tab === 'bom_margin') {
      return {
        title: 'BÁO CÁO GIÁ THÀNH BOM ĐA CẤP & XÓI MÒN BIÊN LỢI NHUẬN',
        subtitle: `Tổng SKU: ${skuRows.length}  |  SKU cảnh báo xói mòn biên: ${bi?.kpis?.marginErosionCount ?? 0}`,
        fileName: 'MiniPIM-BI-BOM-Margin',
        headers: ['Mã SKU', 'Tên hàng hóa', 'Nhóm', 'Loại', 'Giá vốn gốc', 'Giá thành BOM Rollup', 'Giá bán', 'Biên LN %', 'Độ sâu BOM', 'Cảnh báo'],
        rows: skuRows.map(r => [
          r.code, r.name, r.groupName, r.productType, r.costPrice, r.rolledUpBomCost, r.salePrice,
          `${r.marginPct}%`, r.bomDepth, r.marginErosionAlert ? 'Xói mòn biên' : 'An toàn'
        ])
      }
    }
    if (tab === 'syndication') {
      return {
        title: 'BÁO CÁO ĐỒNG BỘ ĐA KÊNH & ĐỘ SẴN SÀNG OUTBOX',
        subtitle: `Tổng SKU: ${readinessRows.length}  |  Outbox Logs: ${outbox.length}`,
        fileName: 'MiniPIM-BI-Syndication-Outbox',
        headers: ['Mã SKU', 'Tên hàng hóa', 'Duyệt', 'Completeness %', 'Shopee', 'TikTokShop', 'Website', 'MiniDMS', 'QinvoiceLite'],
        rows: readinessRows.map(r => {
          const fmtCh = (ch) => {
            const ev = r.channels?.[ch]
            if (!ev) return '—'
            return `${ev.score ?? 0}% (${ev.status})`
          }
          return [r.code, r.name, r.approvalStatus, `${r.completenessScore}%`, fmtCh('Shopee'), fmtCh('TikTokShop'), fmtCh('Website'), fmtCh('MiniDMS'), fmtCh('QinvoiceLite')]
        })
      }
    }
    if (tab === 'dam_compliance') {
      return {
        title: 'BÁO CÁO DAM & TUÂN THỦ PHÁP LÝ VN 2026',
        subtitle: `Tổng tệp DAM: ${bi?.damCoverage?.totalAssets ?? 0}  |  Có Xuất xứ: ${bi?.compliance2026?.withOriginPct ?? 0}%  |  VAT: ${bi?.compliance2026?.withVatPct ?? 0}%`,
        fileName: 'MiniPIM-BI-DAM-Compliance',
        headers: ['Kênh / Chỉ tiêu', 'Loại / Nhóm', 'Ảnh Min (px) / Kết quả', 'Min Completeness', 'Auto-Sync / Ghi chú'],
        rows: [
          ['SKU có ảnh đại diện DAM', 'DAM Coverage', `${bi?.damCoverage?.skusWithImagePct ?? 100}%`, `${bi?.damCoverage?.channelReadyImages ?? 0} ảnh >=800px`, `${bi?.damCoverage?.taggedAssets ?? 0} đã gắn tag`],
          ['Xuất xứ (NĐ 111/2021)', 'Pháp lý VN 2026', `${bi?.compliance2026?.withOriginPct ?? 0}%`, '100%', 'Nhãn gốc xuất xứ'],
          ['Thuế suất VAT (TT78)', 'Pháp lý VN 2026', `${bi?.compliance2026?.withVatPct ?? 0}%`, '100%', 'Hóa đơn QinvoiceLite'],
          ['Barcode / GTIN GS1', 'Pháp lý VN 2026', `${bi?.compliance2026?.withBarcodeOrGtinPct ?? 0}%`, '100%', 'Định danh chuẩn GS1'],
          ...channelConfigs.map(ch => [ch.channelCode, ch.channelType, `${ch.minImagePx}px`, `${ch.minCompleteness}%`, ch.autoSyncOnPublish ? 'Auto-Sync Bật' : 'Auto-Sync Tắt'])
        ]
      }
    }
    return {
      title: 'BÁO CÁO ĐỘ HOÀN THIỆN CATALOG & ĐỒNG BỘ ĐA KÊNH',
      subtitle: `Điểm TB: ${bi?.kpis?.avgCompleteness ?? 0}%  |  SKU sẵn sàng: ${bi?.kpis?.readySkus ?? 0}/${bi?.kpis?.totalSkus ?? 0}`,
      fileName: 'MiniPIM-BI-Completeness-Syndication',
      headers: ['Mã SKU', 'Tên hàng hóa', 'Nhóm', 'Trạng thái duyệt', 'Completeness %', 'Biên LN %', 'Trường còn thiếu'],
      rows: skuRows.map(r => [
        r.code, r.name, r.groupName, r.approvalStatus, `${r.completenessScore}%`, `${r.marginPct}%`,
        (r.missingFields || []).join(', ') || 'Đầy đủ'
      ])
    }
  }

  useVinaPageExport({
    title: buildBiExportSpec().title,
    onExportExcel: bi ? () => api.exportTableExcel(buildBiExportSpec()) : null,
    onExportPdf: bi ? () => api.exportTablePdf(buildBiExportSpec()) : null
  }, [tab, bi, skuRows, priceRows, readinessRows, outbox, channelConfigs])

  const kpis = bi?.kpis || {}

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Báo cáo BI Độ hoàn thiện Catalog, Giá thành BOM &amp; Kênh bán</h1>
          <div className="muted" style={{ fontSize: 12 }}>
            Đánh giá Completeness Score theo trọng số, Roll-up giá thành BOM đa cấp, cảnh báo bán dưới giá vốn &amp; đẩy Outbox đa kênh
          </div>
        </div>
        <div className="sp" />
        <button className="btn ghost sm" onClick={loadAll}><Icon name="refresh" size={14} /> Làm mới</button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {loading && !bi ? (
        <p className="muted">Đang tổng hợp dữ liệu BI Catalog &amp; Pricing…</p>
      ) : (
        <>
          <div className="kpi-grid">
            <div className="kpi">
              <div className="kpi-top"><span className="kpi-label">Completeness Trung bình</span><span className="kpi-icon"><Icon name="chart" /></span></div>
              <div className="kpi-val">{kpis.avgCompleteness ?? 0}%</div>
              <div className="kpi-sub"><span>Sẵn sàng kênh: <b>{kpis.readySkus ?? 0}/{kpis.totalSkus ?? 0}</b></span><span className="delta-up">Mục tiêu ≥ 85%</span></div>
            </div>
            <div className="kpi">
              <div className="kpi-top"><span className="kpi-label">Vòng đời Phê duyệt</span><span className="kpi-icon"><Icon name="shield" /></span></div>
              <div className="kpi-val">{kpis.publishedSkus ?? 0}</div>
              <div className="kpi-sub"><span>Chờ duyệt: <b>{kpis.reviewSkus ?? 0}</b> · Nháp: <b>{kpis.draftSkus ?? 0}</b></span></div>
            </div>
            <div className="kpi">
              <div className="kpi-top"><span className="kpi-label">Cảnh báo Xói mòn Biên</span><span className="kpi-icon"><Icon name="wrench" /></span></div>
              <div className="kpi-val" style={{ color: (kpis.marginErosionCount ?? 0) > 0 ? 'var(--warn)' : 'var(--ok)' }}>{kpis.marginErosionCount ?? 0}</div>
              <div className="kpi-sub"><span>BOM Roll-up / Biên &lt; 10%</span></div>
            </div>
            <div className="kpi">
              <div className="kpi-top"><span className="kpi-label">Kiểm soát Bảng giá</span><span className="kpi-icon"><Icon name="finance" /></span></div>
              <div className="kpi-val">{kpis.expiringSoonPriceCount ?? 0}</div>
              <div className="kpi-sub"><span>Sắp hết hạn · Dưới vốn: <b>{kpis.belowCostPriceCount ?? 0}</b></span></div>
            </div>
            <div className="kpi">
              <div className="kpi-top"><span className="kpi-label">Tỷ lệ Đồng bộ Kênh</span><span className="kpi-icon"><Icon name="globe" /></span></div>
              <div className="kpi-val" style={{ color: 'var(--brand)' }}>{kpis.channelSyncRate ?? 100}%</div>
              <div className="kpi-sub"><span>Outbox Sync Logs: <b>{outbox.length}</b></span></div>
            </div>
          </div>

          <div className="charts-grid">
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <div>
                  <h2 className="card-title">Độ hoàn thiện dữ liệu TB theo Nhóm hàng (%)</h2>
                  <div className="muted">Trọng số: Định danh/VAT 25% · Thuộc tính 25% · Media 20% · Logistics 15% · Giá 15%</div>
                </div>
              </div>
              <EnterpriseBarChart data={groupChartData} height={215} valueFmt={v => `${v}%`} />
            </div>
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <div>
                  <h2 className="card-title">Cơ cấu Vòng đời Phê duyệt SKU</h2>
                  <div className="muted">Draft → Review → Published → Archived (Maker-Checker)</div>
                </div>
              </div>
              <EnterpriseDonutChart slices={approvalSlices} centerLabel="Tổng SKU" />
            </div>
          </div>

          <div className="tabs" style={{ marginTop: 18 }}>
            <button className={`tab-btn ${tab === 'completeness' ? 'active' : ''}`} onClick={() => setTab('completeness')}>
              1. Độ hoàn thiện Catalog ({skuRows.length})
            </button>
            <button className={`tab-btn ${tab === 'bom_margin' ? 'active' : ''}`} onClick={() => setTab('bom_margin')}>
              2. Giá thành BOM &amp; Biên LN ({skuRows.length})
            </button>
            <button className={`tab-btn ${tab === 'price_gov' ? 'active' : ''}`} onClick={() => setTab('price_gov')}>
              3. Quản trị Bảng giá ({priceRows.length})
            </button>
            <button className={`tab-btn ${tab === 'syndication' ? 'active' : ''}`} onClick={() => setTab('syndication')}>
              4. Phân phối Đa kênh &amp; Outbox ({readinessRows.length})
            </button>
            <button className={`tab-btn ${tab === 'dam_compliance' ? 'active' : ''}`} onClick={() => setTab('dam_compliance')}>
              5. DAM &amp; Tuân thủ VN 2026
            </button>
          </div>

          <div className="card">
            <div className="toolbar" style={{ marginBottom: 0 }}>
              <Field label="Lọc nhanh SKU / Tên hàng / Nhóm">
                <input
                  value={q}
                  onChange={e => { setQ(e.target.value); setPage(1) }}
                  placeholder="Nhập mã SKU hoặc tên sản phẩm…"
                />
              </Field>
              {tab === 'syndication' && (
                <>
                  <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', alignSelf: 'flex-end' }}>
                    {['Shopee', 'TikTokShop', 'Lazada', 'Website', 'MiniDMS', 'MiniWMS', 'QinvoiceLite'].map(ch => (
                      <label key={ch} className={`check-chip ${selectedChannels.includes(ch) ? 'on' : ''}`}>
                        <input type="checkbox" checked={selectedChannels.includes(ch)} onChange={() => toggleChannel(ch)} /> {ch}
                      </label>
                    ))}
                  </div>
                  <div style={{ alignSelf: 'flex-end' }}>
                    <button className="btn sm" disabled={syncing} onClick={runOutboxSync}>
                      {syncing ? 'Đang đẩy Outbox…' : 'Đẩy Outbox các SP Published'}
                    </button>
                  </div>
                </>
              )}
            </div>
          </div>

          {tab === 'completeness' && (
            <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Mã SKU</th>
                      <th>Tên hàng hóa</th>
                      <th>Nhóm hàng</th>
                      <th>Phê duyệt</th>
                      <th>Completeness</th>
                      <th>Biến thể</th>
                      <th>Trường còn thiếu</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagedSkus.map(r => (
                      <tr key={r.id}>
                        <td className="mono"><b>{r.code}</b></td>
                        <td>{r.name}</td>
                        <td><span className="pill">{r.groupName}</span></td>
                        <td><ApprovalStatusBadge status={r.approvalStatus} /></td>
                        <td><CompletenessBadge score={r.completenessScore} /></td>
                        <td className="center"><span className="pill">{r.variantsCount}</span></td>
                        <td className="muted" style={{ fontSize: 12 }}>
                          {(r.missingFields || []).length === 0 ? <span className="badge success">Đạt chuẩn 100%</span> : r.missingFields.join(' · ')}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <Pagination
                total={skuRows.length}
                page={page}
                pageSize={pageSize}
                onPageChange={setPage}
                onPageSizeChange={s => { setPageSize(s); setPage(1) }}
              />
            </div>
          )}

          {tab === 'bom_margin' && (
            <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Mã SKU</th>
                      <th>Tên hàng hóa</th>
                      <th>Loại</th>
                      <th className="right">Giá vốn gốc</th>
                      <th className="right">BOM Roll-up</th>
                      <th className="right">Giá bán</th>
                      <th className="right">Biên LN %</th>
                      <th>Độ sâu BOM</th>
                      <th>Cảnh báo biên</th>
                      <th className="right">Cấu thành</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagedSkus.map(r => (
                      <tr key={r.id}>
                        <td className="mono"><b>{r.code}</b></td>
                        <td>{r.name}</td>
                        <td><span className="pill">{r.productType}</span></td>
                        <td className="right tnum">{fmtMoney(r.costPrice)}</td>
                        <td className="right tnum">{r.rolledUpBomCost > 0 ? fmtMoney(r.rolledUpBomCost) : '—'}</td>
                        <td className="right tnum" style={{ fontWeight: 600 }}>{fmtMoney(r.salePrice)}</td>
                        <td className="right tnum" style={{ fontWeight: 700, color: r.marginPct < 10 ? 'var(--err)' : 'var(--ok)' }}>
                          {r.marginPct}%
                        </td>
                        <td className="center">{r.bomDepth > 0 ? <span className="badge info">Cấp {r.bomDepth}</span> : '—'}</td>
                        <td>
                          {r.marginErosionAlert
                            ? <span className="badge danger">Xói mòn biên</span>
                            : <span className="badge success">An toàn</span>}
                        </td>
                        <td className="right">
                          {r.bomCount > 0 ? <button type="button" className="btn ghost xs" onClick={() => openBomTree(r)}>Cây BOM</button> : '—'}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <Pagination
                total={skuRows.length}
                page={page}
                pageSize={pageSize}
                onPageChange={setPage}
                onPageSizeChange={s => { setPageSize(s); setPage(1) }}
              />
            </div>
          )}

          {tab === 'price_gov' && (
            <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Mã SKU</th>
                      <th>ĐVT</th>
                      <th>Khu vực</th>
                      <th>Nhóm KH</th>
                      <th className="right">Giá vốn</th>
                      <th className="right">Giá sau CK</th>
                      <th className="right">Biên LN %</th>
                      <th>Khoảng hiệu lực</th>
                      <th>Trạng thái kiểm soát</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagedPrices.map(p => (
                      <tr key={p.id}>
                        <td className="mono"><b>{p.specCode}</b></td>
                        <td><span className="pill">{p.unitCode}</span></td>
                        <td>{p.areaCode || 'ALL'}</td>
                        <td>{p.customerGrpCode || 'ALL'}</td>
                        <td className="right tnum">{fmtMoney(p.buyPrice)}</td>
                        <td className="right tnum" style={{ fontWeight: 700, color: 'var(--brand)' }}>{fmtMoney(p.netSell)}</td>
                        <td className="right tnum">{p.marginPct}%</td>
                        <td className="mono" style={{ fontSize: 12 }}>{p.effectDTimeStart || '—'} → {p.effectDTimeEnd || '—'}</td>
                        <td>
                          {p.belowCost ? <span className="badge danger">Dưới giá vốn</span>
                            : p.isExpired ? <span className="badge dark">Hết hạn</span>
                            : p.isExpiringSoon ? <span className="badge warning">Sắp hết hạn</span>
                            : p.isEffective ? <span className="badge success">Đang hiệu lực</span>
                            : <span className="badge secondary">Chưa/Ngừng hiệu lực</span>}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <Pagination
                total={priceRows.length}
                page={page}
                pageSize={pageSize}
                onPageChange={setPage}
                onPageSizeChange={s => { setPageSize(s); setPage(1) }}
              />
            </div>
          )}

          {tab === 'syndication' && (
            <>
              <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
                <div className="table-wrap">
                  <table>
                    <thead>
                      <tr>
                        <th>Mã SKU</th>
                        <th>Tên hàng hóa</th>
                        <th>Phê duyệt</th>
                        <th>Completeness</th>
                        <th>Shopee</th>
                        <th>TikTokShop</th>
                        <th>Website</th>
                        <th>MiniDMS</th>
                        <th>QinvoiceLite</th>
                        <th className="right">Kiểm định</th>
                      </tr>
                    </thead>
                    <tbody>
                      {pagedReadiness.map(r => (
                        <tr key={r.id} className="tr-click" onClick={() => setInspectRow(r)}>
                          <td className="mono"><b>{r.code}</b></td>
                          <td>{r.name}</td>
                          <td><ApprovalStatusBadge status={r.approvalStatus} /></td>
                          <td><CompletenessBadge score={r.completenessScore} /></td>
                          {['Shopee', 'TikTokShop', 'Website', 'MiniDMS', 'QinvoiceLite'].map(ch => {
                            const ev = r.channels?.[ch]
                            const cls = ev?.status === 'SYNCED' ? 'success' : ev?.ready ? 'info' : 'danger'
                            const lbl = ev?.status === 'SYNCED' ? `${ev.score ?? 100}% Synced` : ev?.ready ? `${ev.score ?? 100}% Sẵn sàng` : `${ev?.score ?? 0}% Chặn`
                            return (
                              <td key={ch} title={(ev?.reasons || []).join('; ')}>
                                <span className={`badge ${cls}`}>{lbl}</span>
                              </td>
                            )
                          })}
                          <td className="right"><button type="button" className="btn ghost xs" onClick={e => { e.stopPropagation(); setInspectRow(r) }}>Chi tiết</button></td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
                <Pagination
                  total={readinessRows.length}
                  page={page}
                  pageSize={pageSize}
                  onPageChange={setPage}
                  onPageSizeChange={s => { setPageSize(s); setPage(1) }}
                />
              </div>

              <div className="card">
                <div className="card-header">
                  <div>
                    <h2 className="card-title">Lịch sử Outbox Đồng bộ Đa kênh gần đây ({outbox.length})</h2>
                    <div className="muted">Ghi nhận trạng thái SYNCED / BLOCKED và hỗ trợ Retry sau khi bổ sung dữ liệu</div>
                  </div>
                </div>
                <div className="table-wrap">
                  <table>
                    <thead>
                      <tr>
                        <th>Thời điểm</th>
                        <th>Mã SKU</th>
                        <th>Kênh</th>
                        <th>Điểm kênh</th>
                        <th>Trạng thái</th>
                        <th>Chi tiết / Lý do</th>
                        <th className="right">Thao tác</th>
                      </tr>
                    </thead>
                    <tbody>
                      {outbox.slice(0, 15).map(l => (
                        <tr key={l.id}>
                          <td className="mono" style={{ fontSize: 12 }}>{fmtDateTime(l.syncedAtUtc)}</td>
                          <td className="mono"><b>{l.productCode}</b></td>
                          <td><span className="pill">{l.channelCode}</span></td>
                          <td><CompletenessBadge score={l.completenessScore} /></td>
                          <td>
                            <span className={`badge ${l.readinessStatus === 'SYNCED' ? 'success' : 'danger'}`}>
                              {l.readinessStatus}
                            </span>
                          </td>
                          <td className="muted" style={{ fontSize: 12 }}>
                            {(l.missingFields || []).length > 0 ? l.missingFields.join('; ') : 'Payload hợp lệ — đã ghi nhận đồng bộ'}
                          </td>
                          <td className="right">
                            <button type="button" className="btn ghost xs" onClick={() => retryOutbox(l.id)}>Retry</button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>
            </>
          )}

          {tab === 'dam_compliance' && (
            <div className="split-2">
              <div className="card">
                <div className="card-header"><h2 className="card-title">Độ phủ Tài nguyên Số DAM</h2></div>
                <div className="dl">
                  <div className="dl-item"><span className="k">Tổng tệp DAM</span><span className="v">{bi?.damCoverage?.totalAssets ?? 0} ({bi?.damCoverage?.totalImages ?? 0} ảnh)</span></div>
                  <div className="dl-item"><span className="k">Ảnh đạt chuẩn ≥800px</span><span className="v" style={{ color: 'var(--ok)' }}>{bi?.damCoverage?.channelReadyImages ?? 0}</span></div>
                  <div className="dl-item"><span className="k">Đã gắn thẻ DAM Tags</span><span className="v">{bi?.damCoverage?.taggedAssets ?? 0}</span></div>
                  <div className="dl-item"><span className="k">SKU có ảnh đại diện</span><span className="v" style={{ color: 'var(--brand)' }}>{bi?.damCoverage?.skusWithImagePct ?? 100}%</span></div>
                </div>
                <div className="section-h">Cấu hình Quy tắc Chuẩn Kênh ({channelConfigs.length})</div>
                <div className="table-wrap">
                  <table>
                    <thead><tr><th>Kênh</th><th>Loại</th><th>Ảnh Min (px)</th><th>Min Score</th><th>Auto-Sync</th></tr></thead>
                    <tbody>
                      {channelConfigs.map(ch => (
                        <tr key={ch.channelCode}>
                          <td className="mono"><b>{ch.channelCode}</b></td>
                          <td><span className="pill">{ch.channelType}</span></td>
                          <td className="mono">{ch.minImagePx}px</td>
                          <td className="mono">{ch.minCompleteness}%</td>
                          <td><span className={`badge ${ch.autoSyncOnPublish ? 'success' : 'secondary'}`}>{ch.autoSyncOnPublish ? 'Bật' : 'Tắt'}</span></td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>

              <div className="card">
                <div className="card-header"><h2 className="card-title">Tuân thủ Pháp lý VN 2026 (NĐ 111/2021 &amp; TT78)</h2></div>
                <div className="dl">
                  <div className="dl-item"><span className="k">Có Xuất xứ hàng hóa</span><span className="v" style={{ color: 'var(--ok)' }}>{bi?.compliance2026?.withOriginPct ?? 0}%</span></div>
                  <div className="dl-item"><span className="k">Đủ mã Thuế suất VAT</span><span className="v" style={{ color: 'var(--ok)' }}>{bi?.compliance2026?.withVatPct ?? 0}%</span></div>
                  <div className="dl-item"><span className="k">Có Barcode / GTIN GS1</span><span className="v">{bi?.compliance2026?.withBarcodeOrGtinPct ?? 0}%</span></div>
                  <div className="dl-item"><span className="k">Tiêu chuẩn / ISO công bố</span><span className="v">{bi?.compliance2026?.withStdOrExpiryPct ?? 0}%</span></div>
                </div>
                <div className="muted" style={{ fontSize: 12.5 }}>
                  Hàng hóa muốn xuất hóa đơn QinvoiceLite hoặc đồng bộ sàn TMĐT phải đảm bảo đủ mã thuế suất VAT, ĐVT, nhãn gốc xuất xứ theo NĐ 111/2021 và ảnh DAM đạt chuẩn độ phân giải.
                </div>
              </div>
            </div>
          )}

          <DetailDrawer
            open={!!inspectRow}
            wide
            title={inspectRow ? `Kiểm định Đa kênh: ${inspectRow.code} — ${inspectRow.name}` : ''}
            subtitle="Chi tiết từng trường dữ liệu bắt buộc theo Shopee, TikTokShop, Website, MiniDMS, MiniWMS, QinvoiceLite"
            onClose={() => setInspectRow(null)}
            footer={<button type="button" className="btn gray" onClick={() => setInspectRow(null)}>Đóng</button>}
          >
            {inspectRow && Object.entries(inspectRow.channels || {}).map(([chName, ev]) => (
              <div key={chName} className="card" style={{ marginBottom: 12, padding: 12 }}>
                <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
                  <strong>{chName}</strong>
                  <span className={`badge ${ev.ready ? 'success' : 'danger'}`}>{ev.status} · {ev.score ?? 0}%</span>
                </div>
                <div className="table-wrap">
                  <table>
                    <thead><tr><th>Tiêu chí kiểm tra</th><th>Trạng thái</th><th>Chi tiết</th></tr></thead>
                    <tbody>
                      {(ev.checks || []).map((ck, idx) => (
                        <tr key={idx}>
                          <td>{ck.label}</td>
                          <td><span className={`badge ${ck.passed ? 'success' : 'danger'}`}>{ck.passed ? 'Đạt' : 'Thiếu'}</span></td>
                          <td className="muted" style={{ fontSize: 12 }}>{ck.detail}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>
            ))}
          </DetailDrawer>

          {bomTreeModal && (
            <Modal
              title={`Cây Giá thành BOM Đa cấp: ${bomTreeModal.sku.code} — ${bomTreeModal.sku.name}`}
              wide
              onClose={() => setBomTreeModal(null)}
              footer={<button type="button" className="btn gray" onClick={() => setBomTreeModal(null)}>Đóng</button>}
            >
              <div className="dl">
                <div className="dl-item"><span className="k">Giá thành Roll-up</span><span className="v">{fmtMoney(bomTreeModal.rollup.rolledUpCost)}</span></div>
                <div className="dl-item"><span className="k">Giá bán niêm yết</span><span className="v">{fmtMoney(bomTreeModal.sku.salePrice)}</span></div>
                <div className="dl-item"><span className="k">Biên lợi nhuận</span><span className="v" style={{ color: bomTreeModal.rollup.marginErosionAlert ? 'var(--err)' : 'var(--ok)' }}>{bomTreeModal.rollup.marginPct}%</span></div>
                <div className="dl-item"><span className="k">Độ sâu BOM</span><span className="v">Cấp {bomTreeModal.rollup.maxDepth}</span></div>
              </div>
              <div className="table-wrap">
                <table>
                  <thead><tr><th>Cấp</th><th>Mã thành phần</th><th>Tên thành phần</th><th className="right">SL (gồm hao hụt)</th><th className="right">Đơn giá</th><th className="right">Thành tiền Roll-up</th></tr></thead>
                  <tbody>
                    {(bomTreeModal.rollup.breakdown || []).map((b, i) => (
                      <tr key={i}>
                        <td className="mono">L{b.level}</td>
                        <td className="mono">{'— '.repeat(Math.max(0, b.level - 1))}{b.componentCode}</td>
                        <td>{b.componentName}</td>
                        <td className="right tnum">{b.effectiveQty} {b.uom} ({b.scrapPct}%)</td>
                        <td className="right tnum">{fmtMoney(b.unitCost)}</td>
                        <td className="right tnum"><b>{fmtMoney(b.rolledUpCost)}</b></td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </Modal>
          )}
        </>
      )}
    </>
  )
}
