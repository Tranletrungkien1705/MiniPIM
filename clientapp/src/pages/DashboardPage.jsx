/**
 * DashboardPage.jsx: phòng trưng bày sản phẩm. Số lớn là số mặt hàng đủ thông tin; sáu vật trong cảnh là sáu mặt hàng đang cần bổ sung nhất.
 * Mỗi nguồn dữ liệu tải và báo lỗi riêng, một API hỏng không làm trống cả trang.
 */
import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, fmtMoney } from '../api'
import { OrderStatusBadge } from '../components/UiKit'
import { Icon } from '../components/EnterprisePrimitives'
import { VinaWorkflowMap, useVinaPageExport } from '../vinacore-ui/index.js'
import { VinaScene } from '../scene/VinaScene.jsx'
import '@fontsource-variable/fraunces/wght.css'
import './dashboard.css'

const ENOUGH = 90 // ngưỡng "đủ thông tin" của bước kiểm định trong quy trình

const SOURCES = {
  ready: () => api.syndicationReadiness(),
  products: () => api.products(),
  approvals: () => api.approvalsCenter(),
  orders: () => api.orderPos(),
  outbox: () => api.syndicationOutbox({ limit: 200 }),
  prices: () => api.specPrices({ flagActive: '1' }),
  media: () => api.mediaList({ includeFolders: false }),
  dash: () => api.dashboard()
}

function Part({ of, height, children }) {
  if (of.failed) return <p className="gl-failed" role="alert">Không tải được phần này. <button type="button" className="gl-link" onClick={of.retry}>Thử lại</button></p>
  if (!of.data) return <div className="vc-skel" style={{ height }} role="status" aria-label="Đang tải" />
  return children
}

export default function DashboardPage() {
  const nav = useNavigate()
  const [data, setData] = useState({})
  const [failed, setFailed] = useState({})

  useVinaPageExport({
    title: 'Bảng điều hành Quản trị Danh mục (PIM)',
    onExportExcel: () => api.exportPimExcel(),
    onExportPdf: () => api.exportPimPdf()
  }, [])

  const load = useCallback((key) => {
    setFailed(f => ({ ...f, [key]: false }))
    // Máy chủ vừa thức dậy trả lỗi 5xx vài giây đầu: thử lại ngầm rồi mới báo. Lỗi quyền (4xx) báo ngay.
    const attempt = (left) => SOURCES[key]().then(r => setData(d => ({ ...d, [key]: r.data || {} }))).catch(e => (left && !(e.status < 500) ? setTimeout(() => attempt(left - 1), 2500) : setFailed(f => ({ ...f, [key]: true }))))
    attempt(8)
  }, [])
  useEffect(() => { Object.keys(SOURCES).forEach(load) }, [load])
  const part = (key) => ({ data: data[key], failed: failed[key], retry: () => load(key) })

  const rows = useMemo(() => data.ready?.items || [], [data.ready])
  const images = useMemo(() => new Map((Array.isArray(data.products) ? data.products : []).map(p => [p.code, p.imageUrl])), [data.products])
  const enough = rows.filter(r => r.completenessScore >= ENOUGH).length
  const weakest = useMemo(() => [...rows].sort((a, b) => a.completenessScore - b.completenessScore || a.code.localeCompare(b.code)).slice(0, 6), [rows])
  const works = useMemo(() => (data.ready && (data.products || failed.products) ? weakest.map(r => ({ code: r.code, name: r.name, score: r.completenessScore, image: images.get(r.code) })) : undefined), [data.ready, data.products, failed.products, weakest, images])

  const missing = useMemo(() => {
    const n = new Map()
    rows.forEach(r => (r.missingFields || []).forEach(f => n.set(f, (n.get(f) || 0) + 1)))
    return [...n].sort((a, b) => b[1] - a[1]).slice(0, 6)
  }, [rows])
  const groups = useMemo(() => {
    const g = new Map()
    rows.forEach(r => { const x = g.get(r.groupName) || { sum: 0, n: 0 }; x.sum += r.completenessScore; x.n += 1; g.set(r.groupName, x) })
    return [...g].map(([name, x]) => ({ name: name === '—' ? 'Chưa phân nhóm' : name, n: x.n, avg: Math.round(x.sum / x.n) })).sort((a, b) => a.avg - b.avg)
  }, [rows])

  const sum = data.approvals?.summary
  const blocked = (data.outbox?.items || []).filter(x => ['BLOCKED', 'FAILED'].includes(x.readinessStatus)).length
  const todos = [
    sum && { n: sum.reviewProducts, label: 'hồ sơ hàng hóa chờ duyệt', to: '/approvals' },
    sum && { n: sum.draftProducts, label: 'hồ sơ còn là bản nháp', to: '/approvals' },
    sum && { n: sum.pendingOrders, label: 'đơn đại lý chờ duyệt', to: '/orders' },
    sum && { n: sum.priceAlerts, label: 'bảng giá thấp hơn giá vốn', to: '/spec-prices' },
    data.outbox && { n: blocked, label: 'lượt gửi kênh bán bị chặn', to: '/reports?tab=syndication' }
  ].filter(t => t && t.n > 0)

  const orders = data.orders?.items || []
  const dash = data.dash
  const n = (v) => (v === undefined || v === null ? '…' : v)
  const steps = [
    { id: 'b1', stepNo: 1, phase: 'input', title: 'Danh mục nền', subtitle: 'Nhóm hàng, thương hiệu, đơn vị tính, thuế', role: 'Quản trị', count: n(dash?.groups), countLabel: 'nhóm', status: 'ok', to: '/groups?tab=groups' },
    { id: 'b2', stepNo: 2, phase: 'input', title: 'Tạo hàng hóa và định mức', subtitle: `${n(dash?.withBom)} mặt hàng có định mức`, role: 'Sản phẩm', count: n(dash?.products), countLabel: 'mặt hàng', status: 'ok', to: '/products' },
    { id: 'b3', stepNo: 3, phase: 'process', title: 'Bổ sung nội dung và ảnh', subtitle: 'Ảnh, tài liệu, thông số', role: 'Nội dung', count: n(data.media?.count), countLabel: 'tệp', status: 'ok', to: '/media' },
    { id: 'b4', stepNo: 4, phase: 'approve', title: `Kiểm định đủ ${ENOUGH}% và duyệt`, subtitle: 'Người duyệt khác người trình', role: 'Kiểm soát', count: n(sum?.reviewProducts), pendingCount: sum?.reviewProducts || undefined, countLabel: 'chờ duyệt', status: sum?.reviewProducts > 0 ? 'warn' : 'ok', to: '/approvals', passLabel: 'Bảng giá', passRoute: '/spec-prices', failLabel: 'Bổ sung hồ sơ', failRoute: '/products' },
    { id: 'b5', stepNo: 5, phase: 'process', title: 'Đặt giá theo quy cách', subtitle: 'Theo đơn vị tính và khu vực', role: 'Giá bán', count: n(data.prices?.activeCount ?? data.prices?.count ?? data.prices?.items?.length), countLabel: 'bảng giá', status: 'ok', to: '/spec-prices' },
    { id: 'b6', stepNo: 6, phase: 'finance', title: 'Gửi sang kênh bán', subtitle: 'Sàn, website và app bán hàng', role: 'Vận hành', count: n(data.outbox?.count), pendingCount: blocked || undefined, countLabel: 'lượt gửi', status: blocked > 0 ? 'danger' : 'ok', to: '/reports?tab=syndication', failLabel: 'Xem lượt bị chặn', failRoute: '/reports?tab=syndication' },
    { id: 'b7', stepNo: 7, phase: 'done', title: 'Đo độ đủ và biên lợi nhuận', subtitle: 'Theo mặt hàng và định mức', role: 'Quản lý', count: data.ready ? enough : '…', countLabel: 'mặt hàng đủ', status: 'ok', to: '/reports?tab=completeness' }
  ]

  return (
    <div className="gl" data-dash="tap-chi">
      <section className="gl-cover">
        <VinaScene className="gl-scene" load={() => import('../scene/gallery.js')} data={works} label="Sáu mặt hàng cần bổ sung thông tin nhất"
          items={weakest.map(r => ({ label: r.name, note: `đủ ${r.completenessScore}%` }))} onPick={(i) => weakest[i] && nav(`/products/${weakest[i].id}`)} />
        <div className="gl-title">
          <Part of={part('ready')} height={190}>
            <h1><span className="gl-num">{enough}</span> trên {rows.length} sản phẩm đủ thông tin</h1>
            <p>{rows.length === 0 ? 'Chưa có mặt hàng nào trong danh mục.' : `Trung bình mỗi hồ sơ đạt ${Number(data.ready?.summary?.avgCompleteness ?? 0).toLocaleString('vi-VN')}%.`}</p>
          </Part>
          <button type="button" className="gl-cta" onClick={() => nav('/products/new')}>Thêm hàng hóa</button>
        </div>
      </section>

      <section className="gl-spread">
        <div className="gl-todo">
          <h2>Cần làm ngay</h2>
          <Part of={part('approvals')} height={220}>
            {todos.length === 0 ? <p className="gl-quiet">Không còn việc nào chờ xử lý.</p> : (
              <ol>{todos.map(t => <li key={t.label}><button type="button" onClick={() => nav(t.to)}><b>{t.n}</b><span>{t.label}</span><Icon name="chevronRight" size={16} /></button></li>)}</ol>
            )}
          </Part>
        </div>
        <div className="gl-miss">
          <h2>Thông tin hay bị thiếu</h2>
          <Part of={part('ready')} height={220}>
            {missing.length === 0 ? <p className="gl-quiet">Mọi hồ sơ đều đủ thông tin.</p> : (
              <ul>{missing.map(([f, c]) => <li key={f}><span>{f}</span><i style={{ '--w': `${(c / rows.length) * 100}%` }} /><b>{c}</b></li>)}</ul>
            )}
          </Part>
        </div>
      </section>

      <section className="gl-room">
        <header><h2>Sáu hồ sơ cần bổ sung</h2><button type="button" className="gl-link" onClick={() => nav('/reports?tab=completeness')}>Xem cả danh mục</button></header>
        <Part of={part('ready')} height={420}>
          <div className="gl-hang">
            {weakest.map(r => (
              <button type="button" key={r.id} onClick={() => nav(`/products/${r.id}`)}>
{images.get(r.code) ? <img src={images.get(r.code)} alt={r.name} loading="lazy" onError={(e) => { e.currentTarget.replaceWith(Object.assign(document.createElement('span'), { className: 'gl-noimg', textContent: 'Ảnh không mở được' })) }} /> : <span className="gl-noimg">Chưa có ảnh</span>}
                <strong>{r.name}</strong>
                <span className="gl-score">{r.completenessScore}%</span>
                <span className="gl-lack">{(r.missingFields || []).length ? `Thiếu ${(r.missingFields || []).slice(0, 2).join(', ')}${r.missingFields.length > 2 ? ` và ${r.missingFields.length - 2} mục khác` : ''}` : 'Đã đủ thông tin'}</span>
              </button>
            ))}
          </div>
        </Part>
      </section>

      <section className="gl-spread gl-flip">
        <div className="gl-groups">
          <h2>Độ đủ theo nhóm hàng</h2>
          <Part of={part('ready')} height={300}>
            <ul>{groups.map(g => <li key={g.name}><span>{g.name}<small>{g.n} mặt hàng</small></span><i style={{ '--w': `${g.avg}%` }} /><b>{g.avg}%</b></li>)}</ul>
          </Part>
        </div>
        <div className="gl-orders">
          <header><h2>Đơn đại lý mới</h2><button type="button" className="gl-link" onClick={() => nav('/orders')}>Tất cả đơn</button></header>
          <Part of={part('orders')} height={300}>
            {orders.length === 0 ? <p className="gl-quiet">Chưa có đơn nào.</p> : (
              <>
                <ul>{orders.slice(0, 5).map(o => (
                  <li key={o.id}><button type="button" onClick={() => nav(`/order-pos/${o.id}`)}>
                    <span><strong>{o.dealerSubName || o.dealerCode || o.orderPoNo}</strong><small>{o.orderPoNo}</small></span>
                    <OrderStatusBadge status={o.ordStatus} />
                    <span className="gl-money"><b>{fmtMoney(o.totalPriceAfterDiscount)}</b><small>{o.totalValRemain > 0 ? `còn ${fmtMoney(o.totalValRemain)}` : 'đã trả đủ'}</small></span>
                  </button></li>
                ))}</ul>
                <p className="gl-quiet">Tổng {fmtMoney(data.orders?.totals?.ttotalPriceAfterDiscount)}, đã thu {fmtMoney(data.orders?.totals?.ttotalValPaid)}.</p>
              </>
            )}
          </Part>
        </div>
      </section>

      <VinaWorkflowMap title="Đường đi của một mặt hàng" subtitle="" steps={steps} activeStepId={blocked > 0 ? 'b6' : sum?.reviewProducts > 0 ? 'b4' : 'b2'} onSelectStep={(s) => { const to = s?.route || s?.to; if (to) nav(to) }} />
    </div>
  )
}
