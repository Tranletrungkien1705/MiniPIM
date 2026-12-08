import React, { useEffect, useState } from 'react'
import { api, fmtDateTime, fmtMoney } from '../api'
import { ApprovalStatusBadge, CompletenessBadge, Field, Flash, Modal, OrderStatusBadge } from '../components/UiKit'
import { Icon } from '../components/EnterprisePrimitives'

export default function ApprovalCenterPage() {
  const [data, setData] = useState(null)
  const [products, setProducts] = useState([])
  const [loading, setLoading] = useState(true)
  const [msg, setMsg] = useState(null)
  const [actor, setActor] = useState('category.mgr')
  const [versionModal, setVersionModal] = useState(null) // { prod, versions }

  const loadAll = async () => {
    setLoading(true)
    try {
      const [appRes, pRes] = await Promise.all([api.approvalsCenter(), api.products()])
      setData(appRes.data)
      setProducts(pRes.data || [])
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setLoading(false)
    }
  }

  useEffect(() => { loadAll() }, [])

  const approveProd = async (p, targetStatus) => {
    try {
      await api.workflowProduct(p.id, { targetStatus, actor, note: `Duyệt qua Trung tâm Phê duyệt (${targetStatus})` })
      setMsg({ ok: true, text: `Đã chuyển ${p.code} sang ${targetStatus}!` })
      await loadAll()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const approvePo = async (po) => {
    try {
      await api.approveOrderPo(po.id)
      setMsg({ ok: true, text: `Đã duyệt đơn PO ${po.orderPoNo}!` })
      await loadAll()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const openVersions = async (p) => {
    try {
      const r = await api.productVersions(p.id)
      setVersionModal({ prod: p, versions: r.data?.items || [] })
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const createSnap = async () => {
    if (!versionModal) return
    try {
      const r = await api.createProductSnapshot(versionModal.prod.id, { summary: 'Snapshot thủ công từ Approval Center', actor })
      setMsg({ ok: true, text: r.data?.message || 'Đã tạo snapshot!' })
      await openVersions(versionModal.prod)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const rollbackVer = async (vNo) => {
    if (!versionModal) return
    try {
      const r = await api.rollbackProductVersion(versionModal.prod.id, vNo)
      setMsg({ ok: true, text: r.data?.message || `Đã khôi phục v${vNo}!` })
      await openVersions(versionModal.prod)
      await loadAll()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const summary = data?.summary || {}
  const pendingProducts = data?.pendingProducts || []
  const pendingOrders = data?.pendingOrders || []
  const priceAlerts = data?.priceAlerts || []
  const publishedProds = products.filter(p => p.approvalStatus === 'Published').slice(0, 12)

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Trung tâm Phê duyệt Đa tầng &amp; Quản lý Phiên bản (Maker-Checker)</h1>
          <div className="muted" style={{ fontSize: 12 }}>
            Kiểm soát duyệt SKU, đơn PO đại lý, ngoại lệ giá bán dưới vốn và khôi phục Product Version
          </div>
        </div>
        <div className="sp" />
        <div style={{ maxWidth: 200 }}>
          <input value={actor} onChange={e => setActor(e.target.value)} placeholder="Người duyệt (Checker)" title="Tài khoản Checker thực hiện duyệt" />
        </div>
        <button type="button" className="btn ghost sm" onClick={loadAll}><Icon name="refresh" size={14} /> Làm mới</button>
        <button type="button" className="btn ghost sm" onClick={() => api.exportTableExcel({
          title: 'Hang cho Phe duyet PIM',
          fileName: 'MiniPIM-Approvals.xlsx',
          headers: ['Loại', 'Mã', 'Tên / Đối tượng', 'Trạng thái', 'Completeness / Giá trị'],
          rows: [
            ...pendingProducts.map(p => ['SKU', p.code, p.name, p.approvalStatus, `${p.completenessScore}%`]),
            ...pendingOrders.map(o => ['OrderPO', o.orderPoNo, o.dealerSubName || o.dealerCode, o.ordStatus, o.totalPriceAfterDiscount])
          ]
        }).catch(e => setMsg({ ok: false, text: e.message }))}><Icon name="file" size={14} /> Xuất Excel (.xlsx)</button>
        <button type="button" className="btn ghost sm" onClick={() => api.exportTablePdf({
          title: 'BÁO CÁO HÀNG CHỜ PHÊ DUYỆT TẬP TRUNG',
          fileName: 'MiniPIM-Approvals.pdf',
          headers: ['Loại', 'Mã', 'Tên / Đối tượng', 'Trạng thái', 'Chỉ số'],
          rows: [
            ...pendingProducts.map(p => ['SKU', p.code, p.name, p.approvalStatus, `${p.completenessScore}%`]),
            ...pendingOrders.map(o => ['PO', o.orderPoNo, o.dealerSubName || o.dealerCode, o.ordStatus, fmtMoney(o.totalPriceAfterDiscount)])
          ]
        }).catch(e => setMsg({ ok: false, text: e.message }))}><Icon name="printer" size={14} /> In / Tải PDF</button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {loading && !data ? <p className="muted">Đang tải hàng chờ phê duyệt…</p> : (
        <>
          <div className="kpi-grid">
            <div className="kpi">
              <div className="kpi-top"><span className="kpi-label">SKU chờ duyệt (Review)</span><span className="kpi-icon"><Icon name="shield" /></span></div>
              <div className="kpi-val">{summary.reviewProducts ?? 0}</div>
              <div className="kpi-sub"><span>Nháp đang làm giàu: <b>{summary.draftProducts ?? 0}</b></span></div>
            </div>
            <div className="kpi">
              <div className="kpi-top"><span className="kpi-label">Đơn PO Đại lý chờ duyệt</span><span className="kpi-icon"><Icon name="order" /></span></div>
              <div className="kpi-val">{summary.pendingOrders ?? 0}</div>
              <div className="kpi-sub"><span>Cần xác nhận hạn mức &amp; chiết khấu</span></div>
            </div>
            <div className="kpi">
              <div className="kpi-top"><span className="kpi-label">Cảnh báo Giá dưới vốn</span><span className="kpi-icon"><Icon name="finance" /></span></div>
              <div className="kpi-val" style={{ color: (summary.priceAlerts ?? 0) > 0 ? 'var(--warn)' : 'var(--ok)' }}>{summary.priceAlerts ?? 0}</div>
              <div className="kpi-sub"><span>Cần kiểm tra ngoại lệ SpecPrice</span></div>
            </div>
            <div className="kpi">
              <div className="kpi-top"><span className="kpi-label">SKU Đã phát hành (Versioned)</span><span className="kpi-icon"><Icon name="layers" /></span></div>
              <div className="kpi-val">{publishedProds.length}</div>
              <div className="kpi-sub"><span>Hỗ trợ Snapshot &amp; Rollback v1..vN</span></div>
            </div>
          </div>

          <div className="card">
            <div className="card-header">
              <h2 className="card-title">1. Hàng chờ Phê duyệt Hàng hóa (Draft / Review → Published)</h2>
            </div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>SKU</th><th>Tên hàng hóa</th><th>Nhóm</th><th>Completeness</th><th>Maker</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {pendingProducts.map(p => (
                    <tr key={p.id}>
                      <td className="mono"><b>{p.code}</b></td>
                      <td>{p.name}</td>
                      <td><span className="pill">{p.groupName}</span></td>
                      <td><CompletenessBadge score={p.completenessScore} /></td>
                      <td className="muted">{p.submittedBy || '—'}</td>
                      <td><ApprovalStatusBadge status={p.approvalStatus} /></td>
                      <td className="right">
                        <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                          {p.approvalStatus === 'Draft' && <button className="btn ghost xs" onClick={() => approveProd(p, 'Review')}>Trình duyệt</button>}
                          {p.approvalStatus === 'Review' && (
                            <>
                              <button className="btn success xs" onClick={() => approveProd(p, 'Published')}>Phê duyệt</button>
                              <button className="btn gray xs" onClick={() => approveProd(p, 'Draft')}>Trả sửa</button>
                            </>
                          )}
                          <button className="btn ghost xs" onClick={() => openVersions(p)}>Phiên bản</button>
                        </div>
                      </td>
                    </tr>
                  ))}
                  {pendingProducts.length === 0 && <tr><td colSpan={7} className="muted center">Không có SKU chờ duyệt.</td></tr>}
                </tbody>
              </table>
            </div>
          </div>

          <div className="split-2">
            <div className="card">
              <div className="card-header"><h2 className="card-title">2. Đơn đặt hàng Đại lý chờ duyệt ({pendingOrders.length})</h2></div>
              <div className="table-wrap">
                <table>
                  <thead><tr><th>Số PO</th><th>Đại lý</th><th className="right">Giá trị</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
                  <tbody>
                    {pendingOrders.map(o => (
                      <tr key={o.id}>
                        <td className="mono"><b>{o.orderPoNo}</b></td>
                        <td>{o.dealerSubName || o.dealerCode}</td>
                        <td className="right tnum">{fmtMoney(o.totalPriceAfterDiscount)}</td>
                        <td><OrderStatusBadge status={o.ordStatus} /></td>
                        <td className="right"><button className="btn success xs" onClick={() => approvePo(o)}>Duyệt PO</button></td>
                      </tr>
                    ))}
                    {pendingOrders.length === 0 && <tr><td colSpan={5} className="muted center">Không có PO chờ duyệt.</td></tr>}
                  </tbody>
                </table>
              </div>
            </div>

            <div className="card">
              <div className="card-header"><h2 className="card-title">3. Quản lý Phiên bản &amp; Rollback SKU Đã phát hành</h2></div>
              <div className="table-wrap">
                <table>
                  <thead><tr><th>SKU</th><th>Tên hàng hóa</th><th className="right">Giá bán</th><th className="right">Phiên bản</th></tr></thead>
                  <tbody>
                    {publishedProds.map(p => (
                      <tr key={p.id}>
                        <td className="mono"><b>{p.code}</b></td>
                        <td>{p.name}</td>
                        <td className="right tnum">{fmtMoney(p.salePrice)}</td>
                        <td className="right"><button className="btn ghost xs" onClick={() => openVersions(p)}>Lịch sử &amp; Rollback</button></td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          </div>

          {priceAlerts.length > 0 && (
            <div className="card">
              <div className="card-header"><h2 className="card-title">4. Bảng giá Quy cách có Ngoại lệ / Dưới giá vốn ({priceAlerts.length})</h2></div>
              <div className="table-wrap">
                <table>
                  <thead><tr><th>SKU</th><th>ĐVT</th><th>Khu vực</th><th className="right">Giá vốn</th><th className="right">Giá sau CK</th><th>Ghi chú</th></tr></thead>
                  <tbody>
                    {priceAlerts.map(s => (
                      <tr key={s.id}>
                        <td className="mono"><b>{s.specCode}</b></td>
                        <td>{s.unitCode}</td>
                        <td>{s.areaCode}</td>
                        <td className="right tnum">{fmtMoney(s.buyPrice)}</td>
                        <td className="right tnum" style={{ color: 'var(--err)', fontWeight: 700 }}>{fmtMoney(s.netSell)}</td>
                        <td>{s.allowBelowCostOverride ? <span className="badge warning">Override được cấp phép</span> : <span className="badge danger">Dưới giá vốn</span>}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}
        </>
      )}

      {versionModal && (
        <Modal
          title={`Lịch sử Phiên bản: ${versionModal.prod.code} — ${versionModal.prod.name}`}
          wide
          onClose={() => setVersionModal(null)}
          footer={
            <>
              <button type="button" className="btn ghost sm" onClick={createSnap}>+ Tạo Snapshot hiện tại</button>
              <button type="button" className="btn gray" onClick={() => setVersionModal(null)}>Đóng</button>
            </>
          }
        >
          <div className="table-wrap">
            <table>
              <thead><tr><th>Phiên bản</th><th>Trạng thái</th><th>Tóm tắt thay đổi</th><th>Người tạo</th><th>Thời gian</th><th className="right">Thao tác</th></tr></thead>
              <tbody>
                {versionModal.versions.map(v => (
                  <tr key={v.id}>
                    <td className="mono"><b>v{v.versionNo}</b></td>
                    <td><ApprovalStatusBadge status={v.approvalStatus} /></td>
                    <td>{v.changeSummary || 'Snapshot'}</td>
                    <td className="muted">{v.createdBy || '—'}</td>
                    <td className="mono muted" style={{ fontSize: 12 }}>{fmtDateTime(v.createdAtUtc)}</td>
                    <td className="right">
                      <button type="button" className="btn warning xs" onClick={() => rollbackVer(v.versionNo)}>Khôi phục v{v.versionNo}</button>
                    </td>
                  </tr>
                ))}
                {versionModal.versions.length === 0 && <tr><td colSpan={6} className="muted center">Chưa có snapshot phiên bản nào.</td></tr>}
              </tbody>
            </table>
          </div>
        </Modal>
      )}
    </>
  )
}
