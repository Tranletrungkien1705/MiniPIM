import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { api, getApiKey } from '../api'
import {
  VinaAuditDiffDrawer,
  VinaEmptyState,
  VinaFloatingBulkBar,
  VinaKpiStrip,
  VinaListToolbar,
  VinaSavedViewsBar,
  useVinaPageExport,
} from '../vinacore-ui/index.js'

const DOC_TYPES = [
  { code: 'SKU_PRICE', label: 'Thay đổi Giá niêm yết SKU' },
  { code: 'BOM_MULTI', label: 'Duyệt BOM đa dòng mới' },
  { code: 'CHANNEL_PUBLISH', label: 'Xuất bản sản phẩm sang kênh bán' },
]

const DOC_LABELS = Object.fromEntries(DOC_TYPES.map((d) => [d.code, d.label]))

const STATUS_META = {
  Pending: { label: 'Chờ duyệt', bg: '#eff6ff', fg: '#1d4ed8', bd: '#bfdbfe' },
  Escalated: { label: 'Đã leo thang SLA', bg: '#fff7ed', fg: '#c2410c', bd: '#fed7aa' },
  Approved: { label: 'Đã duyệt', bg: '#ecfdf5', fg: '#047857', bd: '#a7f3d0' },
  Rejected: { label: 'Từ chối', bg: '#fef2f2', fg: '#b91c1c', bd: '#fecaca' },
}

const AUDIT_FIELD_LABELS = {
  status: 'Trạng thái hồ sơ',
  currentLevel: 'Cấp duyệt hiện tại',
  currentApproverRole: 'Vai trò duyệt hiện tại',
  currentApproverName: 'Người duyệt hiện tại',
  delegatedTo: 'Ủy quyền duyệt cho',
  slaDeadlineUtc: 'Hạn SLA xử lý (UTC)',
  lastDecisionNote: 'Ý kiến phê duyệt gần nhất',
  amount: 'Giá trị tác động (VNĐ)',
}

const fmtVnd = (n) => `${Number(n || 0).toLocaleString('vi-VN')} đ`
const fmtDt = (iso) => {
  if (!iso) return '—'
  const d = new Date(iso)
  return Number.isNaN(d.getTime())
    ? String(iso)
    : d.toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })
}

async function matrixReq(path, opts = {}) {
  const headers = { 'Content-Type': 'application/json', ...(opts.headers || {}) }
  const apiKey = getApiKey()
  if (apiKey) headers['X-Api-Key'] = apiKey
  const res = await fetch(`/api/v1/approval-matrix${path}`, {
    credentials: 'same-origin',
    method: opts.method || 'GET',
    headers,
    body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined,
  })
  const text = await res.text()
  let data = null
  try { data = text ? JSON.parse(text) : null } catch { data = text }
  if (!res.ok) throw new Error(data?.error || data?.message || `Lỗi HTTP ${res.status}`)
  return data
}

const EMPTY_RULE_FORM = {
  id: null,
  ruleCode: '',
  docType: 'SKU_PRICE',
  name: '',
  minAmount: 0,
  maxAmount: '',
  slaHours: 12,
  escalateToRole: 'Giám đốc Thương mại',
  delegateFrom: '',
  delegateTo: '',
  delegateUntilUtc: '',
  delegateReason: '',
  isActive: true,
  steps: [
    { level: 1, role: 'Quản lý Ngành hàng', approverName: 'Nguyễn Thu Hà', approverEmail: '', slaHours: 8 },
    { level: 2, role: 'Giám đốc Thương mại', approverName: 'Lê Mạnh Hùng', approverEmail: '', slaHours: 12 },
  ],
}

export default function ApprovalMatrixPage() {
  const [tab, setTab] = useState('queue')
  const [requests, setRequests] = useState([])
  const [rules, setRules] = useState([])
  const [summary, setSummary] = useState({
    pendingCount: 0,
    escalatedCount: 0,
    overdueCount: 0,
    approvedTodayCount: 0,
    activeRulesCount: 0,
    delegatedRulesCount: 0,
  })
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [flash, setFlash] = useState(null)

  const [q, setQ] = useState('')
  const [statusFilter, setStatusFilter] = useState('all')
  const [levelFilter, setLevelFilter] = useState('')
  const [overdueOnly, setOverdueOnly] = useState(false)
  const [selectedIds, setSelectedIds] = useState([])

  const [auditState, setAuditState] = useState({ open: false, title: '', subtitle: '', entries: [] })
  const [decisionModal, setDecisionModal] = useState(null)
  const [decisionNote, setDecisionNote] = useState('')
  const [ruleModalOpen, setRuleModalOpen] = useState(false)
  const [ruleForm, setRuleForm] = useState(EMPTY_RULE_FORM)
  const [newReqOpen, setNewReqOpen] = useState(false)
  const [newReqForm, setNewReqForm] = useState({
    docType: 'SKU_PRICE',
    docNo: '',
    title: '',
    summary: '',
    amount: 65000000,
    requesterName: '',
    requesterDept: 'Quản trị Danh mục PIM',
  })

  const notify = useCallback((ok, text) => {
    setFlash({ ok, text })
    if (ok) {
      setTimeout(() => setFlash((cur) => (cur?.text === text ? null : cur)), 4500)
    }
  }, [])

  const loadAll = useCallback(async () => {
    setLoading(true)
    try {
      const sp = new URLSearchParams()
      if (q.trim()) sp.set('q', q.trim())
      if (statusFilter && statusFilter !== 'all') sp.set('status', statusFilter)
      if (levelFilter) sp.set('level', levelFilter)
      if (overdueOnly) sp.set('overdueOnly', 'true')
      const query = sp.toString() ? `?${sp.toString()}` : ''

      const [reqRes, ruleRes] = await Promise.all([
        matrixReq(`/requests${query}`),
        matrixReq('/rules'),
      ])
      setRequests(reqRes?.items || [])
      if (reqRes?.summary) setSummary(reqRes.summary)
      setRules(ruleRes?.items || [])
      setSelectedIds((prev) => prev.filter((id) => (reqRes?.items || []).some((r) => r.id === id && (r.status === 'Pending' || r.status === 'Escalated'))))
    } catch (e) {
      notify(false, e?.message || 'Không tải được dữ liệu Ma trận Duyệt đa cấp.')
    } finally {
      setLoading(false)
    }
  }, [q, statusFilter, levelFilter, overdueOnly, notify])

  useEffect(() => {
    loadAll()
  }, [loadAll])

  const exportRows = useMemo(
    () => requests.map((r) => [
      r.requestCode,
      DOC_LABELS[r.docType] || r.docType,
      r.docNo,
      r.title,
      fmtVnd(r.amount),
      `Cấp ${r.currentLevel}/${r.totalLevels}`,
      r.delegatedTo ? `${r.currentApproverName} (Ủy quyền: ${r.delegatedTo})` : r.currentApproverName,
      STATUS_META[r.status]?.label || r.status,
      fmtDt(r.slaDeadlineUtc),
    ]),
    [requests]
  )

  useVinaPageExport({
    title: 'Ma trận Duyệt đa cấp — MiniPIM',
    onExportExcel: () => api.exportTableExcel({
      title: 'Ma trận Duyệt đa cấp — MiniPIM',
      fileName: 'MiniPIM-ApprovalMatrix.xlsx',
      columns: ['Mã phiếu', 'Loại nghiệp vụ', 'Chứng từ', 'Tiêu đề', 'Giá trị tác động', 'Cấp duyệt', 'Người duyệt / Ủy quyền', 'Trạng thái', 'Hạn SLA'],
      rows: exportRows,
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'Ma trận Duyệt đa cấp — MiniPIM',
      fileName: 'MiniPIM-ApprovalMatrix.pdf',
      columns: ['Mã phiếu', 'Loại nghiệp vụ', 'Chứng từ', 'Tiêu đề', 'Giá trị', 'Cấp', 'Người duyệt', 'Trạng thái', 'SLA'],
      rows: exportRows,
    }),
  }, [exportRows])

  const openAudit = async (req) => {
    try {
      const res = await matrixReq(`/requests/${req.id}/audit`)
      setAuditState({
        open: true,
        title: `Lịch sử sửa · ${res.requestCode}`,
        subtitle: res.title,
        entries: res.entries || [],
      })
    } catch (e) {
      notify(false, e?.message || 'Không tải được lịch sử kiểm toán.')
    }
  }

  const submitDecision = async () => {
    if (!decisionModal) return
    setBusy(true)
    try {
      await matrixReq(`/requests/${decisionModal.req.id}/decide`, {
        method: 'POST',
        body: { action: decisionModal.action, comment: decisionNote },
      })
      const verb = decisionModal.action === 'approve' ? 'phê duyệt' : decisionModal.action === 'reject' ? 'từ chối' : 'leo thang vượt cấp'
      notify(true, `Đã ${verb} hồ sơ ${decisionModal.req.requestCode} và ghi nhật ký thay đổi.`)
      setDecisionModal(null)
      setDecisionNote('')
      await loadAll()
    } catch (e) {
      notify(false, e?.message || 'Xử lý phê duyệt thất bại.')
    } finally {
      setBusy(false)
    }
  }

  const handleBatchApprove = async () => {
    if (selectedIds.length === 0) return
    setBusy(true)
    try {
      const res = await matrixReq('/requests/batch-approve', {
        method: 'POST',
        body: { ids: selectedIds, comment: 'Phê duyệt hàng loạt từ Ma trận Duyệt đa cấp PIM.' },
      })
      notify(true, `Đã phê duyệt hàng loạt ${res.approvedCount} hồ sơ thành công (ghi đủ Audit Log).`)
      setSelectedIds([])
      await loadAll()
    } catch (e) {
      notify(false, e?.message || 'Phê duyệt hàng loạt thất bại.')
    } finally {
      setBusy(false)
    }
  }

  const openRuleModal = (rule = null) => {
    if (!rule) {
      setRuleForm({ ...EMPTY_RULE_FORM, steps: EMPTY_RULE_FORM.steps.map((s) => ({ ...s })) })
    } else {
      setRuleForm({
        id: rule.id,
        ruleCode: rule.ruleCode || '',
        docType: rule.docType || 'SKU_PRICE',
        name: rule.name || '',
        minAmount: rule.minAmount ?? 0,
        maxAmount: rule.maxAmount ?? '',
        slaHours: rule.slaHours ?? 12,
        escalateToRole: rule.escalateToRole || 'Giám đốc Thương mại',
        delegateFrom: rule.delegateFrom || '',
        delegateTo: rule.delegateTo || '',
        delegateUntilUtc: rule.delegateUntilUtc ? String(rule.delegateUntilUtc).slice(0, 10) : '',
        delegateReason: rule.delegateReason || '',
        isActive: rule.isActive !== false,
        steps: (rule.steps || []).map((s, idx) => ({
          level: idx + 1,
          role: s.role || '',
          approverName: s.approverName || '',
          approverEmail: s.approverEmail || '',
          slaHours: s.slaHours || 8,
        })),
      })
    }
    setRuleModalOpen(true)
  }

  const saveRule = async (e) => {
    e.preventDefault()
    setBusy(true)
    try {
      const payload = {
        ruleCode: ruleForm.ruleCode,
        docType: ruleForm.docType,
        name: ruleForm.name,
        minAmount: Number(ruleForm.minAmount || 0),
        maxAmount: ruleForm.maxAmount === '' || ruleForm.maxAmount === null ? null : Number(ruleForm.maxAmount),
        slaHours: Number(ruleForm.slaHours || 12),
        escalateToRole: ruleForm.escalateToRole,
        delegateFrom: ruleForm.delegateFrom || null,
        delegateTo: ruleForm.delegateTo || null,
        delegateUntilUtc: ruleForm.delegateUntilUtc ? `${ruleForm.delegateUntilUtc}T23:59:59Z` : null,
        delegateReason: ruleForm.delegateReason || null,
        isActive: Boolean(ruleForm.isActive),
        steps: ruleForm.steps.map((s, idx) => ({
          level: idx + 1,
          role: s.role,
          approverName: s.approverName,
          approverEmail: s.approverEmail || null,
          slaHours: Number(s.slaHours || 8),
        })),
      }
      if (ruleForm.id) {
        await matrixReq(`/rules/${ruleForm.id}`, { method: 'PUT', body: payload })
        notify(true, `Đã cập nhật quy tắc ${ruleForm.ruleCode || ruleForm.name}.`)
      } else {
        await matrixReq('/rules', { method: 'POST', body: payload })
        notify(true, `Đã tạo mới quy tắc hạn mức "${ruleForm.name}".`)
      }
      setRuleModalOpen(false)
      await loadAll()
    } catch (err) {
      notify(false, err?.message || 'Lưu quy tắc thất bại.')
    } finally {
      setBusy(false)
    }
  }

  const createNewRequest = async (e) => {
    e.preventDefault()
    setBusy(true)
    try {
      const res = await matrixReq('/requests', {
        method: 'POST',
        body: { ...newReqForm, amount: Number(newReqForm.amount || 0) },
      })
      notify(true, `Đã trình hồ sơ ${res.item?.requestCode} theo đúng ma trận hạn mức (${res.item?.totalLevels} cấp duyệt).`)
      setNewReqOpen(false)
      setNewReqForm({ docType: 'SKU_PRICE', docNo: '', title: '', summary: '', amount: 65000000, requesterName: '', requesterDept: 'Quản trị Danh mục PIM' })
      await loadAll()
    } catch (err) {
      notify(false, err?.message || 'Tạo hồ sơ trình duyệt thất bại.')
    } finally {
      setBusy(false)
    }
  }

  const actionableIds = useMemo(
    () => requests.filter((r) => r.status === 'Pending' || r.status === 'Escalated').map((r) => r.id),
    [requests]
  )

  const toggleSelect = (id) => {
    setSelectedIds((prev) => (prev.includes(id) ? prev.filter((x) => x !== id) : [...prev, id]))
  }

  const toggleSelectAll = () => {
    if (selectedIds.length === actionableIds.length && actionableIds.length > 0) setSelectedIds([])
    else setSelectedIds(actionableIds)
  }

  const kpiItems = useMemo(() => [
    {
      key: 'pending',
      label: 'Chờ duyệt',
      value: summary.pendingCount ?? 0,
      tone: 'brand',
      subtext: `${summary.escalatedCount ?? 0} hồ sơ đang leo thang`,
      active: tab === 'queue' && statusFilter === 'Pending' && !overdueOnly,
      onClick: () => { setTab('queue'); setStatusFilter('Pending'); setOverdueOnly(false); setLevelFilter('') },
    },
    {
      key: 'overdue',
      label: 'Quá hạn SLA',
      value: summary.overdueCount ?? 0,
      tone: 'danger',
      delta: (summary.overdueCount ?? 0) > 0 ? 'Cần xử lý ngay' : 'Đúng hạn',
      deltaType: (summary.overdueCount ?? 0) > 0 ? 'down' : 'up',
      subtext: 'Cảnh báo vượt ngưỡng SLA',
      active: tab === 'queue' && overdueOnly,
      onClick: () => { setTab('queue'); setOverdueOnly(true); setStatusFilter('all'); setLevelFilter('') },
    },
    {
      key: 'approved',
      label: 'Đã duyệt hôm nay',
      value: summary.approvedTodayCount ?? 0,
      tone: 'info',
      subtext: 'Ghi đủ nhật ký trước/sau',
      active: tab === 'queue' && statusFilter === 'Approved' && !overdueOnly,
      onClick: () => { setTab('queue'); setStatusFilter('Approved'); setOverdueOnly(false); setLevelFilter('') },
    },
    {
      key: 'rules',
      label: 'Quy tắc hạn mức',
      value: summary.activeRulesCount ?? rules.length,
      tone: 'warn',
      subtext: `${summary.delegatedRulesCount ?? 0} quy tắc đang ủy quyền`,
      active: tab === 'rules',
      onClick: () => setTab('rules'),
    },
  ], [summary, tab, statusFilter, overdueOnly, rules.length])

  const defaultViews = useMemo(() => [
    { id: 'v_pending', name: 'Chờ phê duyệt', filters: { status: 'Pending', overdueOnly: false, level: '' }, count: summary.pendingCount },
    { id: 'v_overdue', name: 'Quá hạn SLA', filters: { status: 'all', overdueOnly: true, level: '' }, count: summary.overdueCount },
    { id: 'v_escalated', name: 'Đã leo thang vượt cấp', filters: { status: 'Escalated', overdueOnly: false, level: '' }, count: summary.escalatedCount },
    { id: 'v_level2', name: 'Đang chờ Cấp 2+', filters: { status: 'all', overdueOnly: false, level: '2' } },
    { id: 'v_approved', name: 'Đã hoàn tất duyệt', filters: { status: 'Approved', overdueOnly: false, level: '' } },
  ], [summary])

  const currentFilters = useMemo(
    () => ({ status: statusFilter, overdueOnly, level: levelFilter, q }),
    [statusFilter, overdueOnly, levelFilter, q]
  )

  return (
    <div data-no-row-detail="true" style={{ width: '100%', maxWidth: '100%', overflowX: 'hidden' }}>
      <div style={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', justifyContent: 'space-between', gap: 12, marginBottom: 14 }}>
        <div style={{ minWidth: 0 }}>
          <h1 style={{ margin: 0, fontSize: 21, fontWeight: 800, color: '#0f172a' }}>Ma trận Duyệt đa cấp · PIM</h1>
          <div style={{ fontSize: 13, color: '#64748b', marginTop: 2 }}>
            Phê duyệt thay đổi Giá niêm yết SKU, BOM đa dòng mới &amp; Xuất bản sản phẩm đa kênh kèm Ủy quyền nghỉ phép
          </div>
        </div>
        <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
          <button type="button" className={`btn sm ${tab === 'queue' ? '' : 'ghost'}`} onClick={() => setTab('queue')}>
            Hàng đợi phê duyệt ({requests.length})
          </button>
          <button type="button" className={`btn sm ${tab === 'rules' ? '' : 'ghost'}`} onClick={() => setTab('rules')}>
            Cấu hình Ma trận Hạn mức &amp; Ủy quyền ({rules.length})
          </button>
        </div>
      </div>

      {flash && (
        <div
          role="status"
          style={{
            marginBottom: 12,
            padding: '10px 14px',
            borderRadius: 10,
            border: `1px solid ${flash.ok ? '#86efac' : '#fca5a5'}`,
            background: flash.ok ? '#f0fdf4' : '#fef2f2',
            color: flash.ok ? '#166534' : '#991b1b',
            display: 'flex',
            justifyContent: 'space-between',
            alignItems: 'center',
            gap: 10,
            fontSize: 13,
            fontWeight: 600,
          }}
        >
          <span>{flash.text}</span>
          <button type="button" className="btn ghost xs" onClick={() => setFlash(null)}>Đóng</button>
        </div>
      )}

      <VinaKpiStrip items={kpiItems} loading={loading && requests.length === 0} />

      {tab === 'queue' ? (
        <div className="card" style={{ padding: 14, maxWidth: '100%' }}>
          <VinaSavedViewsBar
            appCode="minipim"
            screenKey="approval-matrix"
            currentFilters={currentFilters}
            defaultViews={defaultViews}
            onApplyView={(f) => {
              setStatusFilter(f.status || 'all')
              setOverdueOnly(Boolean(f.overdueOnly))
              setLevelFilter(f.level || '')
              if (f.q !== undefined) setQ(f.q)
            }}
            onResetFilters={() => {
              setStatusFilter('all')
              setOverdueOnly(false)
              setLevelFilter('')
              setQ('')
            }}
          />

          <VinaListToolbar
            searchValue={q}
            onSearchChange={setQ}
            searchPlaceholder="Tìm mã phiếu, mã SKU/BOM, tiêu đề, người duyệt..."
            filters={[
              { key: 'all', label: 'Tất cả', active: statusFilter === 'all' && !overdueOnly, onClick: () => { setStatusFilter('all'); setOverdueOnly(false) } },
              { key: 'Pending', label: 'Chờ duyệt', count: summary.pendingCount, active: statusFilter === 'Pending' && !overdueOnly, onClick: () => { setStatusFilter('Pending'); setOverdueOnly(false) } },
              { key: 'Escalated', label: 'Leo thang', count: summary.escalatedCount, active: statusFilter === 'Escalated', onClick: () => { setStatusFilter('Escalated'); setOverdueOnly(false) } },
              { key: 'Overdue', label: 'Quá hạn SLA', count: summary.overdueCount, active: overdueOnly, onClick: () => { setOverdueOnly((v) => !v); setStatusFilter('all') } },
              { key: 'Approved', label: 'Đã duyệt', active: statusFilter === 'Approved', onClick: () => { setStatusFilter('Approved'); setOverdueOnly(false) } },
              { key: 'Rejected', label: 'Từ chối', active: statusFilter === 'Rejected', onClick: () => { setStatusFilter('Rejected'); setOverdueOnly(false) } },
            ]}
            primaryAction={{ label: 'Trình duyệt mới', onClick: () => setNewReqOpen(true) }}
          />

          {requests.length === 0 && !loading ? (
            <VinaEmptyState
              title="Không có hồ sơ nào khớp bộ lọc"
              description="Đặt lại bộ lọc để xem toàn bộ hàng đợi hoặc trình hồ sơ PIM mới."
              action={{ label: 'Đặt lại bộ lọc', onClick: () => { setStatusFilter('all'); setOverdueOnly(false); setLevelFilter(''); setQ('') } }}
            />
          ) : (
            <div style={{ width: '100%', maxWidth: '100%', overflowX: 'auto', marginTop: 10 }}>
              <table className="tbl" style={{ width: '100%', borderCollapse: 'collapse', minWidth: 860 }}>
                <thead>
                  <tr>
                    <th style={{ width: 36, textAlign: 'center' }}>
                      <input
                        type="checkbox"
                        aria-label="Chọn tất cả hồ sơ chờ duyệt"
                        checked={actionableIds.length > 0 && selectedIds.length === actionableIds.length}
                        onChange={toggleSelectAll}
                      />
                    </th>
                    <th>Mã phiếu &amp; Nghiệp vụ</th>
                    <th>Nội dung trình duyệt</th>
                    <th style={{ textAlign: 'right' }}>Giá trị tác động</th>
                    <th>Tiến độ đa cấp &amp; Ủy quyền</th>
                    <th>Trạng thái &amp; SLA</th>
                    <th style={{ textAlign: 'right' }}>Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {requests.map((r) => {
                    const st = STATUS_META[r.status] || STATUS_META.Pending
                    const canAct = r.status === 'Pending' || r.status === 'Escalated'
                    return (
                      <tr key={r.id}>
                        <td style={{ textAlign: 'center' }}>
                          <input
                            type="checkbox"
                            disabled={!canAct}
                            checked={selectedIds.includes(r.id)}
                            onChange={() => toggleSelect(r.id)}
                            aria-label={`Chọn ${r.requestCode}`}
                          />
                        </td>
                        <td>
                          <div style={{ fontWeight: 700, fontFamily: 'monospace', fontSize: 12.5 }}>{r.requestCode}</div>
                          <div style={{ fontSize: 12, color: '#0f766e', fontWeight: 600 }}>{DOC_LABELS[r.docType] || r.docType}</div>
                          <div style={{ fontSize: 11.5, color: '#64748b' }}>Chứng từ: {r.docNo}</div>
                        </td>
                        <td style={{ maxWidth: 300 }}>
                          <div style={{ fontWeight: 700, color: '#0f172a', fontSize: 13 }}>{r.title}</div>
                          {r.summary ? <div style={{ fontSize: 12, color: '#475569', marginTop: 2 }}>{r.summary}</div> : null}
                          <div style={{ fontSize: 11.5, color: '#64748b', marginTop: 3 }}>
                            Người trình: <b>{r.requesterName}</b> ({r.requesterDept})
                          </div>
                        </td>
                        <td style={{ textAlign: 'right', fontWeight: 700, whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' }}>
                          {fmtVnd(r.amount)}
                          <div style={{ fontSize: 11, fontWeight: 500, color: '#64748b' }}>{r.ruleCode}</div>
                        </td>
                        <td>
                          <div style={{ display: 'flex', alignItems: 'center', gap: 4, flexWrap: 'wrap', marginBottom: 4 }}>
                            {(r.steps || []).map((s) => {
                              const done = s.status === 'Approved'
                              const rej = s.status === 'Rejected'
                              const esc = s.status === 'Escalated'
                              const cur = s.level === r.currentLevel && canAct
                              const bg = done ? '#dcfce7' : rej ? '#fee2e2' : esc ? '#ffedd5' : cur ? '#dbeafe' : '#f1f5f9'
                              const fg = done ? '#166534' : rej ? '#991b1b' : esc ? '#9a3412' : cur ? '#1d4ed8' : '#64748b'
                              return (
                                <span
                                  key={s.level}
                                  title={`Cấp ${s.level}: ${s.role} (${s.approverName})`}
                                  style={{ padding: '2px 7px', borderRadius: 999, fontSize: 11, fontWeight: 700, background: bg, color: fg }}
                                >
                                  B{s.level}·{done ? '✓' : rej ? '✕' : esc ? '↑' : cur ? '●' : '○'}
                                </span>
                              )
                            })}
                            <span style={{ fontSize: 11.5, color: '#475569', fontWeight: 600 }}>
                              Cấp {r.currentLevel}/{r.totalLevels}
                            </span>
                          </div>
                          <div style={{ fontSize: 12, fontWeight: 600, color: '#0f172a' }}>
                            {r.currentApproverRole} · {r.currentApproverName}
                          </div>
                          {r.delegatedTo && (
                            <div style={{ fontSize: 11.5, color: '#7c3aed', fontWeight: 600, marginTop: 2 }}>
                              ↪ Ủy quyền nghỉ phép: {r.delegatedTo}
                            </div>
                          )}
                        </td>
                        <td>
                          <span style={{
                            display: 'inline-block',
                            padding: '3px 9px',
                            borderRadius: 999,
                            fontSize: 11.5,
                            fontWeight: 700,
                            background: st.bg,
                            color: st.fg,
                            border: `1px solid ${st.bd}`,
                            whiteSpace: 'nowrap',
                          }}>
                            {st.label}
                          </span>
                          <div style={{ fontSize: 11.5, color: r.isOverdue ? '#b91c1c' : '#64748b', fontWeight: r.isOverdue ? 700 : 500, marginTop: 4 }}>
                            {r.isOverdue ? `⚠ Quá hạn SLA ${r.overdueHours}h` : `Hạn SLA: ${fmtDt(r.slaDeadlineUtc)}`}
                          </div>
                        </td>
                        <td style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>
                          <div style={{ display: 'inline-flex', gap: 5, flexWrap: 'wrap', justifyContent: 'flex-end' }}>
                            {canAct && (
                              <>
                                <button type="button" className="btn xs" disabled={busy} onClick={() => { setDecisionModal({ req: r, action: 'approve' }); setDecisionNote('') }}>Duyệt</button>
                                <button type="button" className="btn ghost xs" disabled={busy} onClick={() => { setDecisionModal({ req: r, action: 'escalate' }); setDecisionNote('') }}>Leo thang</button>
                                <button type="button" className="btn danger xs" disabled={busy} onClick={() => { setDecisionModal({ req: r, action: 'reject' }); setDecisionNote('') }}>Từ chối</button>
                              </>
                            )}
                            <button type="button" className="btn ghost xs" onClick={() => openAudit(r)}>Lịch sử sửa</button>
                          </div>
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
          )}
        </div>
      ) : (
        <div className="card" style={{ padding: 14, maxWidth: '100%' }}>
          <div style={{ display: 'flex', flexWrap: 'wrap', justifyContent: 'space-between', alignItems: 'center', gap: 10, marginBottom: 12 }}>
            <div>
              <h2 style={{ margin: 0, fontSize: 16, fontWeight: 800 }}>Cấu hình Ma trận Hạn mức &amp; Ủy quyền khi nghỉ phép</h2>
              <div style={{ fontSize: 12.5, color: '#64748b' }}>
                Thiết lập chuỗi duyệt cho Giá niêm yết SKU, BOM đa dòng và Xuất bản kênh bán
              </div>
            </div>
            <button type="button" className="btn sm" onClick={() => openRuleModal(null)}>+ Thêm quy tắc hạn mức</button>
          </div>

          <div style={{ width: '100%', maxWidth: '100%', overflowX: 'auto' }}>
            <table className="tbl" style={{ width: '100%', borderCollapse: 'collapse', minWidth: 820 }}>
              <thead>
                <tr>
                  <th>Mã &amp; Tên quy tắc</th>
                  <th>Loại nghiệp vụ</th>
                  <th>Ngưỡng giá trị (VNĐ)</th>
                  <th>Chuỗi cấp duyệt (N-Step)</th>
                  <th>SLA &amp; Leo thang</th>
                  <th>Ủy quyền nghỉ phép</th>
                  <th style={{ textAlign: 'right' }}>Cấu hình</th>
                </tr>
              </thead>
              <tbody>
                {rules.map((rule) => (
                  <tr key={rule.id}>
                    <td>
                      <div style={{ fontWeight: 700, fontFamily: 'monospace', fontSize: 12 }}>{rule.ruleCode}</div>
                      <div style={{ fontWeight: 600, color: '#0f172a', fontSize: 13 }}>{rule.name}</div>
                    </td>
                    <td><span style={{ fontSize: 12, fontWeight: 600, color: '#0f766e' }}>{DOC_LABELS[rule.docType] || rule.docType}</span></td>
                    <td style={{ whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums', fontSize: 12.5 }}>
                      {fmtVnd(rule.minAmount)} → {rule.maxAmount != null ? fmtVnd(rule.maxAmount) : 'Không giới hạn'}
                    </td>
                    <td>
                      <div style={{ display: 'flex', flexWrap: 'wrap', gap: 5 }}>
                        {(rule.steps || []).map((s) => (
                          <span key={s.level} style={{ padding: '2px 8px', borderRadius: 8, background: '#f1f5f9', fontSize: 11.5, fontWeight: 600 }}>
                            Cấp {s.level}: {s.role} ({s.approverName})
                          </span>
                        ))}
                      </div>
                    </td>
                    <td style={{ fontSize: 12 }}>
                      <div><b>{rule.slaHours} giờ</b></div>
                      <div style={{ color: '#c2410c' }}>↑ {rule.escalateToRole}</div>
                    </td>
                    <td style={{ fontSize: 12 }}>
                      {rule.delegationActive ? (
                        <div style={{ color: '#6d28d9', fontWeight: 600 }}>
                          <div>{rule.delegateFrom || 'Người duyệt'} → {rule.delegateTo}</div>
                          <div style={{ fontSize: 11, color: '#64748b' }}>
                            Đến: {fmtDt(rule.delegateUntilUtc)}{rule.delegateReason ? ` · ${rule.delegateReason}` : ''}
                          </div>
                        </div>
                      ) : (
                        <span style={{ color: '#94a3b8' }}>Không ủy quyền</span>
                      )}
                    </td>
                    <td style={{ textAlign: 'right' }}>
                      <button type="button" className="btn ghost xs" onClick={() => openRuleModal(rule)}>Chỉnh sửa</button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      <VinaFloatingBulkBar
        selectedCount={selectedIds.length}
        totalCount={actionableIds.length}
        unitLabel="hồ sơ chờ duyệt"
        onSelectAll={() => setSelectedIds(actionableIds)}
        onClearSelection={() => setSelectedIds([])}
        actions={[
          {
            key: 'batch-approve',
            label: 'Phê duyệt hàng loạt',
            variant: 'primary',
            loading: busy,
            onClick: handleBatchApprove,
          },
        ]}
      />

      <VinaAuditDiffDrawer
        open={auditState.open}
        onClose={() => setAuditState((s) => ({ ...s, open: false }))}
        title={auditState.title}
        subtitle={auditState.subtitle}
        entries={auditState.entries}
        fieldLabels={AUDIT_FIELD_LABELS}
      />

      {decisionModal && (
        <div
          style={{ position: 'fixed', inset: 0, background: 'rgba(15,23,42,0.45)', display: 'grid', placeItems: 'center', zIndex: 1200, padding: 12 }}
          onClick={() => setDecisionModal(null)}
        >
          <div
            className="card"
            style={{ width: '100%', maxWidth: 'min(480px, calc(100vw - 24px))', maxHeight: '90dvh', overflowY: 'auto', padding: 18, margin: 0 }}
            onClick={(e) => e.stopPropagation()}
          >
            <h3 style={{ margin: '0 0 6px', fontSize: 16 }}>
              {decisionModal.action === 'approve' ? 'Xác nhận Phê duyệt hồ sơ' : decisionModal.action === 'reject' ? 'Từ chối hồ sơ trình duyệt' : 'Leo thang vượt cấp (SLA)'}
            </h3>
            <div style={{ fontSize: 13, color: '#475569', marginBottom: 12 }}>
              <b>{decisionModal.req.requestCode}</b> — {decisionModal.req.title}
            </div>
            <label style={{ display: 'block', fontSize: 12.5, fontWeight: 600, marginBottom: 6 }}>Ý kiến / Ghi chú kiểm toán</label>
            <textarea
              rows={3}
              value={decisionNote}
              onChange={(e) => setDecisionNote(e.target.value)}
              placeholder="Nhập ý kiến phê duyệt hoặc lý do từ chối/leo thang..."
              style={{ width: '100%', padding: 10, borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 16, boxSizing: 'border-box' }}
            />
            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, marginTop: 14 }}>
              <button type="button" className="btn ghost sm" onClick={() => setDecisionModal(null)}>Hủy</button>
              <button
                type="button"
                className={`btn sm ${decisionModal.action === 'reject' ? 'danger' : ''}`}
                disabled={busy}
                onClick={submitDecision}
              >
                {busy ? 'Đang lưu...' : decisionModal.action === 'approve' ? 'Xác nhận Duyệt' : decisionModal.action === 'reject' ? 'Xác nhận Từ chối' : 'Xác nhận Leo thang'}
              </button>
            </div>
          </div>
        </div>
      )}

      {ruleModalOpen && (
        <div
          style={{ position: 'fixed', inset: 0, background: 'rgba(15,23,42,0.45)', display: 'grid', placeItems: 'center', zIndex: 1200, padding: 12 }}
          onClick={() => setRuleModalOpen(false)}
        >
          <form
            className="card"
            onSubmit={saveRule}
            style={{ width: '100%', maxWidth: 'min(680px, calc(100vw - 24px))', maxHeight: '90dvh', overflowY: 'auto', padding: 18, margin: 0 }}
            onClick={(e) => e.stopPropagation()}
          >
            <h3 style={{ margin: '0 0 12px', fontSize: 16 }}>
              {ruleForm.id ? 'Chỉnh sửa Quy tắc Hạn mức & Ủy quyền' : 'Thêm mới Quy tắc Ma trận Duyệt'}
            </h3>

            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 10 }}>
              <div>
                <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Mã quy tắc</label>
                <input value={ruleForm.ruleCode} onChange={(e) => setRuleForm({ ...ruleForm, ruleCode: e.target.value })} placeholder="VD: PIM-PRICE-L4" style={{ width: '100%', padding: 8, borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 16, boxSizing: 'border-box' }} />
              </div>
              <div>
                <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Loại nghiệp vụ</label>
                <select value={ruleForm.docType} onChange={(e) => setRuleForm({ ...ruleForm, docType: e.target.value })} style={{ width: '100%', padding: 8, borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 16, boxSizing: 'border-box' }}>
                  {DOC_TYPES.map((d) => <option key={d.code} value={d.code}>{d.label}</option>)}
                </select>
              </div>
              <div style={{ gridColumn: '1 / -1' }}>
                <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Tên quy tắc *</label>
                <input required value={ruleForm.name} onChange={(e) => setRuleForm({ ...ruleForm, name: e.target.value })} placeholder="VD: Thay đổi giá SKU 50 - 200 triệu" style={{ width: '100%', padding: 8, borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 16, boxSizing: 'border-box' }} />
              </div>
              <div>
                <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Hạn mức từ (VNĐ)</label>
                <input type="number" min="0" value={ruleForm.minAmount} onChange={(e) => setRuleForm({ ...ruleForm, minAmount: e.target.value })} style={{ width: '100%', padding: 8, borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 16, boxSizing: 'border-box' }} />
              </div>
              <div>
                <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Hạn mức đến (để trống = không giới hạn)</label>
                <input type="number" min="0" value={ruleForm.maxAmount} onChange={(e) => setRuleForm({ ...ruleForm, maxAmount: e.target.value })} style={{ width: '100%', padding: 8, borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 16, boxSizing: 'border-box' }} />
              </div>
              <div>
                <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Hạn SLA mặc định (giờ)</label>
                <input type="number" min="1" value={ruleForm.slaHours} onChange={(e) => setRuleForm({ ...ruleForm, slaHours: e.target.value })} style={{ width: '100%', padding: 8, borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 16, boxSizing: 'border-box' }} />
              </div>
              <div>
                <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Leo thang khi quá SLA tới</label>
                <input value={ruleForm.escalateToRole} onChange={(e) => setRuleForm({ ...ruleForm, escalateToRole: e.target.value })} style={{ width: '100%', padding: 8, borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 16, boxSizing: 'border-box' }} />
              </div>
            </div>

            <div style={{ marginTop: 14, padding: 12, borderRadius: 10, background: '#f8fafc', border: '1px solid #e2e8f0' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 8 }}>
                <strong style={{ fontSize: 13 }}>Các bước duyệt tuần tự (N-Step)</strong>
                <button
                  type="button"
                  className="btn ghost xs"
                  onClick={() => setRuleForm((f) => ({
                    ...f,
                    steps: [...f.steps, { level: f.steps.length + 1, role: '', approverName: '', approverEmail: '', slaHours: 8 }],
                  }))}
                >
                  + Thêm cấp duyệt
                </button>
              </div>
              {ruleForm.steps.map((s, idx) => (
                <div key={idx} style={{ display: 'grid', gridTemplateColumns: '64px 1fr 1fr 78px auto', gap: 6, marginBottom: 6, alignItems: 'center' }}>
                  <span style={{ fontSize: 12, fontWeight: 700 }}>Cấp {idx + 1}</span>
                  <input required placeholder="Vai trò duyệt" value={s.role} onChange={(e) => {
                    const next = [...ruleForm.steps]; next[idx] = { ...next[idx], role: e.target.value }; setRuleForm({ ...ruleForm, steps: next })
                  }} style={{ padding: 7, borderRadius: 6, border: '1px solid #cbd5e1', fontSize: 14, minWidth: 0 }} />
                  <input required placeholder="Họ tên người duyệt" value={s.approverName} onChange={(e) => {
                    const next = [...ruleForm.steps]; next[idx] = { ...next[idx], approverName: e.target.value }; setRuleForm({ ...ruleForm, steps: next })
                  }} style={{ padding: 7, borderRadius: 6, border: '1px solid #cbd5e1', fontSize: 14, minWidth: 0 }} />
                  <input type="number" min="1" title="SLA (giờ)" value={s.slaHours} onChange={(e) => {
                    const next = [...ruleForm.steps]; next[idx] = { ...next[idx], slaHours: e.target.value }; setRuleForm({ ...ruleForm, steps: next })
                  }} style={{ padding: 7, borderRadius: 6, border: '1px solid #cbd5e1', fontSize: 14, minWidth: 0 }} />
                  <button
                    type="button"
                    className="btn ghost xs"
                    disabled={ruleForm.steps.length <= 1}
                    onClick={() => setRuleForm((f) => ({ ...f, steps: f.steps.filter((_, i) => i !== idx) }))}
                  >
                    Xóa
                  </button>
                </div>
              ))}
            </div>

            <div style={{ marginTop: 12, padding: 12, borderRadius: 10, background: '#faf5ff', border: '1px solid #e9d5ff' }}>
              <strong style={{ display: 'block', fontSize: 13, color: '#6d28d9', marginBottom: 8 }}>Ủy quyền duyệt tạm thời khi nghỉ phép / công tác</strong>
              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))', gap: 8 }}>
                <input placeholder="Người ủy quyền (đang nghỉ)" value={ruleForm.delegateFrom} onChange={(e) => setRuleForm({ ...ruleForm, delegateFrom: e.target.value })} style={{ padding: 8, borderRadius: 8, border: '1px solid #d8b4fe', fontSize: 15, boxSizing: 'border-box' }} />
                <input placeholder="Người nhận ủy quyền duyệt" value={ruleForm.delegateTo} onChange={(e) => setRuleForm({ ...ruleForm, delegateTo: e.target.value })} style={{ padding: 8, borderRadius: 8, border: '1px solid #d8b4fe', fontSize: 15, boxSizing: 'border-box' }} />
                <input type="date" value={ruleForm.delegateUntilUtc} onChange={(e) => setRuleForm({ ...ruleForm, delegateUntilUtc: e.target.value })} style={{ padding: 8, borderRadius: 8, border: '1px solid #d8b4fe', fontSize: 15, boxSizing: 'border-box' }} />
                <input placeholder="Lý do ủy quyền" value={ruleForm.delegateReason} onChange={(e) => setRuleForm({ ...ruleForm, delegateReason: e.target.value })} style={{ padding: 8, borderRadius: 8, border: '1px solid #d8b4fe', fontSize: 15, boxSizing: 'border-box' }} />
              </div>
            </div>

            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, marginTop: 14 }}>
              <button type="button" className="btn ghost sm" onClick={() => setRuleModalOpen(false)}>Đóng</button>
              <button type="submit" className="btn sm" disabled={busy}>{busy ? 'Đang lưu...' : 'Lưu cấu hình'}</button>
            </div>
          </form>
        </div>
      )}

      {newReqOpen && (
        <div
          style={{ position: 'fixed', inset: 0, background: 'rgba(15,23,42,0.45)', display: 'grid', placeItems: 'center', zIndex: 1200, padding: 12 }}
          onClick={() => setNewReqOpen(false)}
        >
          <form
            className="card"
            onSubmit={createNewRequest}
            style={{ width: '100%', maxWidth: 'min(520px, calc(100vw - 24px))', maxHeight: '90dvh', overflowY: 'auto', padding: 18, margin: 0 }}
            onClick={(e) => e.stopPropagation()}
          >
            <h3 style={{ margin: '0 0 12px', fontSize: 16 }}>Trình hồ sơ phê duyệt mới (Tự khớp Ma trận Hạn mức)</h3>
            <div style={{ display: 'grid', gap: 10 }}>
              <div>
                <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Loại nghiệp vụ</label>
                <select value={newReqForm.docType} onChange={(e) => setNewReqForm({ ...newReqForm, docType: e.target.value })} style={{ width: '100%', padding: 8, borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 16 }}>
                  {DOC_TYPES.map((d) => <option key={d.code} value={d.code}>{d.label}</option>)}
                </select>
              </div>
              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 8 }}>
                <div>
                  <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Số chứng từ / Mã SKU</label>
                  <input value={newReqForm.docNo} onChange={(e) => setNewReqForm({ ...newReqForm, docNo: e.target.value })} placeholder="VD: PRC-2026-102" style={{ width: '100%', padding: 8, borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 16, boxSizing: 'border-box' }} />
                </div>
                <div>
                  <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Giá trị tác động (VNĐ)</label>
                  <input type="number" min="0" value={newReqForm.amount} onChange={(e) => setNewReqForm({ ...newReqForm, amount: e.target.value })} style={{ width: '100%', padding: 8, borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 16, boxSizing: 'border-box' }} />
                </div>
              </div>
              <div>
                <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Tiêu đề trình duyệt *</label>
                <input required value={newReqForm.title} onChange={(e) => setNewReqForm({ ...newReqForm, title: e.target.value })} placeholder="VD: Cập nhật giá bán niêm yết 12 SKU Phụ kiện" style={{ width: '100%', padding: 8, borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 16, boxSizing: 'border-box' }} />
              </div>
              <div>
                <label style={{ display: 'block', fontSize: 12, fontWeight: 600, marginBottom: 4 }}>Diễn giải chi tiết</label>
                <textarea rows={2} value={newReqForm.summary} onChange={(e) => setNewReqForm({ ...newReqForm, summary: e.target.value })} style={{ width: '100%', padding: 8, borderRadius: 8, border: '1px solid #cbd5e1', fontSize: 16, boxSizing: 'border-box' }} />
              </div>
            </div>
            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, marginTop: 14 }}>
              <button type="button" className="btn ghost sm" onClick={() => setNewReqOpen(false)}>Hủy</button>
              <button type="submit" className="btn sm" disabled={busy}>{busy ? 'Đang gửi...' : 'Gửi trình duyệt'}</button>
            </div>
          </form>
        </div>
      )}
    </div>
  )
}
