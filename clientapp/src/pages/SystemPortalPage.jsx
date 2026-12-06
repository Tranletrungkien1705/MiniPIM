/**
 * SystemPortalPage.jsx — Cổng Hệ thống &amp; Trình khám phá Biz Web API.
 * Port 1:1 từ:
 * - ProductCenter.Web/Views/Home/About.cshtml
 * - ProductCenter.Web/Views/Home/Contact.cshtml
 * - ProductCenter.Biz.Web/Views/Home/Index.cshtml
 */
import React, { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api } from '../api'
import { Flash } from '../components/UiKit'
import { Icon } from '../components/EnterprisePrimitives'

const PORTAL_TABS = ['about', 'contact', 'biz']

/**
 * Trang Thông tin Hệ thống, Liên hệ &amp; ProductCenter.Biz.Web API Portal.
 */
export default function SystemPortalPage() {
  const [searchParams, setSearchParams] = useSearchParams()
  const urlTab = searchParams.get('tab')
  const [tab, setTabState] = useState(() => (PORTAL_TABS.includes(urlTab) ? urlTab : 'about')) // about | contact | biz

  useEffect(() => {
    if (urlTab && PORTAL_TABS.includes(urlTab) && urlTab !== tab) {
      setTabState(urlTab)
    }
  }, [urlTab])

  const setTab = (next) => {
    setTabState(next)
    setSearchParams({ tab: next }, { replace: true })
  }
  const [about, setAbout] = useState(null)
  const [contact, setContact] = useState(null)
  const [biz, setBiz] = useState(null)
  const [err, setErr] = useState('')
  const [tryRes, setTryRes] = useState(null)

  useEffect(() => {
    Promise.all([api.portalAbout(), api.portalContact(), api.portalBizIndex()])
      .then(([a, c, b]) => {
        setAbout(a.data)
        setContact(c.data)
        setBiz(b.data)
      })
      .catch(e => setErr(e.message))
  }, [])

  const tryEndpoint = async (samplePath) => {
    try {
      const r = await api.tryRawGet(samplePath)
      setTryRes({ path: samplePath, ok: true, data: r.data })
    } catch (e) {
      setTryRes({ path: samplePath, ok: false, data: { error: e.message } })
    }
  }

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Cổng Hệ thống &amp; Biz API Explorer</h1>
          <div className="muted">port 1:1 About.cshtml, Contact.cshtml &amp; ProductCenter.Biz.Web/Views/Home/Index.cshtml</div>
        </div>
        <div className="sp" />
        <a href="/swagger" target="_blank" rel="noreferrer" className="btn ghost sm">Mở Swagger OpenAPI</a>
      </div>

      {err && <Flash msg={{ ok: false, text: err }} />}

      <div className="tabs">
        <button className={`tab-btn ${tab === 'about' ? 'active' : ''}`} onClick={() => setTab('about')}>1. Giới thiệu (About.cshtml)</button>
        <button className={`tab-btn ${tab === 'contact' ? 'active' : ''}`} onClick={() => setTab('contact')}>2. Liên hệ &amp; Hỗ trợ (Contact.cshtml)</button>
        <button className={`tab-btn ${tab === 'biz' ? 'active' : ''}`} onClick={() => setTab('biz')}>3. Biz Web API Portal (Biz.Web/Index.cshtml)</button>
      </div>

      {tab === 'about' && about && (
        <>
          <div className="card">
            <div className="card-header">
              <div>
                <h2 className="card-title">{about.applicationName}</h2>
                <div className="muted">port 1:1 About.cshtml — SystemInfo · Nguồn: {about.sourceOrigin}</div>
              </div>
              <div className="row" style={{ flex: 'none' }}>
                <span className="badge success">{about.version}</span>
                <span className="badge info">{about.databaseProvider}</span>
                <span className="badge secondary">Cache: {about.cacheEnabled ? 'Redis' : 'Memory/Direct'}</span>
              </div>
            </div>
            <p style={{ marginTop: 0 }}>{about.description}</p>
            <div className="kpi-grid">
              <div className="kpi"><div className="kpi-top"><span className="kpi-label">Sản phẩm (SKU)</span><span className="kpi-icon"><Icon name="package" /></span></div><div className="kpi-val">{about.stats?.products}</div></div>
              <div className="kpi"><div className="kpi-top"><span className="kpi-label">Nhóm sản phẩm</span><span className="kpi-icon"><Icon name="layers" /></span></div><div className="kpi-val">{about.stats?.productGroups}</div></div>
              <div className="kpi"><div className="kpi-top"><span className="kpi-label">Khách hàng / ĐT</span><span className="kpi-icon"><Icon name="users" /></span></div><div className="kpi-val">{about.stats?.customers}</div></div>
              <div className="kpi"><div className="kpi-top"><span className="kpi-label">Đơn đặt hàng PO</span><span className="kpi-icon"><Icon name="order" /></span></div><div className="kpi-val">{about.stats?.orderPos}</div></div>
              <div className="kpi"><div className="kpi-top"><span className="kpi-label">Tài nguyên Media</span><span className="kpi-icon"><Icon name="image" /></span></div><div className="kpi-val">{about.stats?.mediaAssets}</div></div>
            </div>

            <div className="section-h">Kiến trúc kỹ thuật</div>
            <div className="row" style={{ marginBottom: 14 }}>
              {(about.architectureStack || []).map((s, i) => <span key={i} className="pill">{s}</span>)}
            </div>

            <div className="section-h">Ma trận phủ 100% chuyển đổi 1:1</div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Phân hệ</th><th>Màn hình nguồn (2019.4.ProductCenter)</th><th>Route SPA</th><th>Trạng thái</th></tr></thead>
                <tbody>
                  {(about.modules || []).map((m, i) => (
                    <tr key={i}>
                      <td><b>{m.moduleName}</b></td>
                      <td className="muted">{m.sourceScreens}</td>
                      <td className="mono">{m.targetRoute}</td>
                      <td><span className="badge success">{m.status}</span></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        </>
      )}

      {tab === 'contact' && contact && (
        <div className="card">
          <div className="card-header">
            <div>
              <h2 className="card-title">{contact.companyName}</h2>
              <div className="muted">port 1:1 Contact.cshtml — EnterpriseSupport</div>
            </div>
            <span className="badge primary">SLA 24/7</span>
          </div>
          <p>{contact.slaSummary}</p>
          <div className="dl">
            <div className="dl-item"><span className="k">Hotline hỗ trợ</span><span className="v">{contact.hotline}</span></div>
            <div className="dl-item"><span className="k">Email Kỹ thuật (Support)</span><span className="v">{contact.supportEmail}</span></div>
            <div className="dl-item"><span className="k">Email Kinh doanh (Marketing)</span><span className="v">{contact.marketingEmail}</span></div>
          </div>

          <div className="section-h">Hệ thống văn phòng &amp; chi nhánh khu vực</div>
          <div className="form-grid-3">
            {(contact.branches || []).map((b, i) => (
              <div key={i} className="card" style={{ margin: 0, background: 'var(--surface-subtle)' }}>
                <span className="badge primary" style={{ marginBottom: 8 }}>{b.region}</span>
                <h3>{b.officeName}</h3>
                <div className="muted" style={{ marginBottom: 8 }}>{b.address}</div>
                <div className="mono" style={{ fontSize: 12 }}>{b.phone} · {b.email}</div>
              </div>
            ))}
          </div>
        </div>
      )}

      {tab === 'biz' && biz && (
        <div className="card">
          <div className="card-header">
            <div>
              <h2 className="card-title">{biz.serviceName}</h2>
              <div className="muted">port 1:1 ProductCenter.Biz.Web/Views/Home/Index.cshtml — BizApiPortal</div>
            </div>
            <span className="pill">{biz.authScheme}</span>
          </div>

          {(biz.endpointGroups || []).map((g, gi) => (
            <div key={gi} style={{ marginBottom: 18 }}>
              <div className="section-h">
                <span>{g.groupTitle}</span>
                <span className="muted" style={{ fontWeight: 400, textTransform: 'none' }}>{g.description}</span>
              </div>
              <div className="table-wrap">
                <table>
                  <thead><tr><th>Method</th><th>Endpoint</th><th>Mô tả nghiệp vụ</th><th className="right">Kiểm thử</th></tr></thead>
                  <tbody>
                    {(g.endpoints || []).map((ep, ei) => (
                      <tr key={ei}>
                        <td><span className="badge info">{ep.method}</span></td>
                        <td className="mono"><b>{ep.path}</b></td>
                        <td>{ep.summary}</td>
                        <td className="right">
                          <button className="btn xs ghost" onClick={() => tryEndpoint(ep.samplePath)}>Gọi thử</button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          ))}

          {tryRes && (
            <div style={{ marginTop: 16 }}>
              <div className="section-h">
                <span>Kết quả gọi API: <span className="mono">{tryRes.path}</span></span>
                <span className={`badge ${tryRes.ok ? 'success' : 'danger'}`}>{tryRes.ok ? 'HTTP 200 OK' : 'Lỗi'}</span>
              </div>
              <pre style={{ background: '#0f172a', color: '#e2e8f0', padding: 14, borderRadius: 10, overflowX: 'auto', fontSize: 12, margin: 0, maxHeight: 320 }}>
                {JSON.stringify(tryRes.data, null, 2)}
              </pre>
            </div>
          )}
        </div>
      )}
    </>
  )
}
