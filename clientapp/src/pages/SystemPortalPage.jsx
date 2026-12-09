import React, { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api } from '../api'
import { Flash } from '../components/UiKit'
import { Icon } from '../components/EnterprisePrimitives'
import { useVinaPageExport } from '../vinacore-ui/index.js'

const PORTAL_TABS = ['about', 'contact', 'biz']

const cleanText = (s) => (s || '')
  .replace(/\.cshtml/gi, '')

export default function SystemPortalPage() {
  const [searchParams, setSearchParams] = useSearchParams()
  const urlTab = searchParams.get('tab')
  const [tab, setTabState] = useState(() => (PORTAL_TABS.includes(urlTab) ? urlTab : 'about'))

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

  useVinaPageExport(
    tab === 'about'
      ? {
          title: 'Giới thiệu Hệ thống & Phân hệ MiniPIM',
          onExportExcel: about
            ? () => api.exportTableExcel({
                title: 'Tổng quan Hệ thống & Phân hệ MiniPIM Enterprise',
                fileName: 'MiniPIM-Portal-About.xlsx',
                headers: ['Phân hệ nghiệp vụ', 'Đường dẫn SPA', 'Trạng thái', 'CSDL'],
                rows: (about.modules || []).map(m => [cleanText(m.moduleName), m.targetRoute, 'Đang hoạt động', about.databaseProvider || 'Database'])
              })
            : null,
          onExportPdf: about
            ? () => api.exportTablePdf({
                title: 'TỔNG QUAN HỆ THỐNG & PHÂN HỆ MINIPIM',
                fileName: 'MiniPIM-Portal-About.pdf',
                headers: ['Phân hệ nghiệp vụ', 'Đường dẫn SPA', 'Trạng thái'],
                rows: (about.modules || []).map(m => [cleanText(m.moduleName), m.targetRoute, 'Đang hoạt động'])
              })
            : null
        }
      : tab === 'contact'
        ? {
            title: 'Danh bạ Hỗ trợ & Chi nhánh MiniPIM',
            onExportExcel: contact
              ? () => api.exportTableExcel({
                  title: 'Danh bạ Trung tâm Hỗ trợ & Chi nhánh Khu vực',
                  fileName: 'MiniPIM-Portal-Contact.xlsx',
                  headers: ['Khu vực', 'Văn phòng / Chi nhánh', 'Địa chỉ', 'Điện thoại', 'Email Kỹ thuật'],
                  rows: (contact.branches || []).map(b => [b.region, cleanText(b.officeName), b.address, b.phone, contact.supportEmail || ''])
                })
              : null,
            onExportPdf: contact
              ? () => api.exportTablePdf({
                  title: 'DANH BẠ HỖ TRỢ & CHI NHÁNH MINIPIM',
                  fileName: 'MiniPIM-Portal-Contact.pdf',
                  headers: ['Khu vực', 'Văn phòng', 'Địa chỉ', 'Điện thoại'],
                  rows: (contact.branches || []).map(b => [b.region, cleanText(b.officeName), b.address, b.phone])
                })
              : null
          }
        : {
            title: 'Cổng Kết nối Dữ liệu & API MiniPIM',
            onExportExcel: biz
              ? () => {
                  const rows = (biz.endpointGroups || []).flatMap(g =>
                    (g.endpoints || []).map(ep => [cleanText(g.groupTitle), ep.method, ep.path, cleanText(ep.summary)])
                  )
                  return api.exportTableExcel({
                    title: 'Danh mục Cổng Kết nối Dữ liệu Doanh nghiệp',
                    fileName: 'MiniPIM-Portal-Endpoints.xlsx',
                    headers: ['Nhóm dịch vụ', 'Phương thức', 'Đường dẫn API', 'Mô tả nghiệp vụ'],
                    rows
                  })
                }
              : null,
            onExportPdf: biz
              ? () => {
                  const rows = (biz.endpointGroups || []).flatMap(g =>
                    (g.endpoints || []).map(ep => [cleanText(g.groupTitle), ep.method, ep.path, cleanText(ep.summary)])
                  )
                  return api.exportTablePdf({
                    title: 'DANH MỤC CỔNG KẾT NỐI DỮ LIỆU MINIPIM',
                    fileName: 'MiniPIM-Portal-Endpoints.pdf',
                    headers: ['Nhóm dịch vụ', 'Method', 'Endpoint', 'Mô tả'],
                    rows
                  })
                }
              : null
          },
    [tab, about, contact, biz]
  )

  return (
    <>
      <div className="toolbar">
        <div>
          <h1 style={{ margin: 0 }}>Thông tin Hệ thống &amp; Cổng Kết nối</h1>
          <div className="muted">Tổng quan vận hành nền tảng, thông số kỹ thuật, tích hợp hệ thống và kênh hỗ trợ doanh nghiệp</div>
        </div>
      </div>

      {err && <Flash msg={{ ok: false, text: err }} />}

      <div className="tabs">
        <button className={`tab-btn ${tab === 'about' ? 'active' : ''}`} onClick={() => setTab('about')}>1. Giới thiệu Hệ thống</button>
        <button className={`tab-btn ${tab === 'contact' ? 'active' : ''}`} onClick={() => setTab('contact')}>2. Liên hệ &amp; Hỗ trợ</button>
        <button className={`tab-btn ${tab === 'biz' ? 'active' : ''}`} onClick={() => setTab('biz')}>3. Cổng Kết nối Dữ liệu</button>
      </div>

      {tab === 'about' && about && (
        <div className="card">
          <div className="card-header">
            <div>
              <h2 className="card-title">MiniPIM Enterprise Catalog Suite</h2>
              <div className="muted">Nền tảng Quản trị Dữ liệu Sản phẩm Tập trung</div>
            </div>
            <div className="row" style={{ flex: 'none' }}>
              <span className="badge success">v2.0 Enterprise</span>
              <span className="badge info">{about.databaseProvider}</span>
              <span className="badge secondary">Bộ nhớ đệm: {about.cacheEnabled ? 'Redis' : 'Memory'}</span>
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

          <div className="section-h">Phân hệ nghiệp vụ</div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Phân hệ</th><th>Đường dẫn</th><th>Trạng thái</th></tr></thead>
              <tbody>
                {(about.modules || []).map((m, i) => (
                  <tr key={i}>
                    <td><b>{cleanText(m.moduleName)}</b></td>
                    <td className="mono">{m.targetRoute}</td>
                    <td><span className="badge success">Đang hoạt động</span></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {tab === 'contact' && contact && (
        <div className="card">
          <div className="card-header">
            <div>
              <h2 className="card-title">Trung tâm Hỗ trợ Giải pháp Doanh nghiệp</h2>
              <div className="muted">Kênh tiếp nhận yêu cầu kỹ thuật và đồng bộ dữ liệu</div>
            </div>
            <span className="badge primary">SLA 24/7</span>
          </div>
          <p>{contact.slaSummary}</p>
          <div className="dl">
            <div className="dl-item"><span className="k">Hotline hỗ trợ</span><span className="v">{contact.hotline}</span></div>
            <div className="dl-item"><span className="k">Email Kỹ thuật</span><span className="v">{contact.supportEmail}</span></div>
            <div className="dl-item"><span className="k">Email Kinh doanh</span><span className="v">{contact.marketingEmail}</span></div>
          </div>

          <div className="section-h">Hệ thống văn phòng &amp; chi nhánh khu vực</div>
          <div className="form-grid-3">
            {(contact.branches || []).map((b, i) => (
              <div key={i} className="card" style={{ margin: 0, background: 'var(--surface-subtle)' }}>
                <span className="badge primary" style={{ marginBottom: 8 }}>{b.region}</span>
                <h3>{cleanText(b.officeName)}</h3>
                <div className="muted" style={{ marginBottom: 8 }}>{b.address}</div>
                <div className="mono" style={{ fontSize: 12 }}>{b.phone}</div>
              </div>
            ))}
          </div>
        </div>
      )}

      {tab === 'biz' && biz && (
        <div className="card">
          <div className="card-header">
            <div>
              <h2 className="card-title">Cổng Kết nối Dữ liệu Doanh nghiệp</h2>
              <div className="muted">Kiểm tra khả năng đồng bộ danh mục chuẩn hóa giữa các phân hệ</div>
            </div>
            <span className="pill">{biz.authScheme}</span>
          </div>

          {(biz.endpointGroups || []).map((g, gi) => (
            <div key={gi} style={{ marginBottom: 18 }}>
              <div className="section-h">
                <span>{cleanText(g.groupTitle)}</span>
                <span className="muted" style={{ fontWeight: 400, textTransform: 'none' }}>{g.description}</span>
              </div>
              <div className="table-wrap">
                <table>
                  <thead><tr><th>Phương thức</th><th>Dịch vụ</th><th>Mô tả nghiệp vụ</th><th className="right">Kiểm tra</th></tr></thead>
                  <tbody>
                    {(g.endpoints || []).map((ep, ei) => (
                      <tr key={ei}>
                        <td><span className="badge info">{ep.method}</span></td>
                        <td className="mono"><b>{ep.path}</b></td>
                        <td>{cleanText(ep.summary)}</td>
                        <td className="right">
                          <button className="btn xs ghost" onClick={() => tryEndpoint(ep.samplePath)}>Kiểm tra</button>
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
                <span>Kết quả phản hồi: <span className="mono">{tryRes.path}</span></span>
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
