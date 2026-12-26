import { useMemo, useState } from 'react'
import { useI18n } from '../i18n/locale-context'
import { manualSections, manualUpdatedAt, type ManualBlock, type ManualCell } from '../manual/content'

/** 検索対象テキストをセクション全体から集める（両言語にヒットさせる） */
function sectionHaystack(section: (typeof manualSections)[number]): string {
  const parts: string[] = [section.title.ja, section.title.en]
  for (const b of section.blocks) {
    switch (b.kind) {
      case 'p':
      case 'h3':
      case 'note':
        parts.push(b.text.ja, b.text.en)
        break
      case 'ul':
      case 'ol':
        for (const i of b.items) parts.push(i.ja, i.en)
        break
      case 'code':
        parts.push(b.text)
        break
      case 'table':
        for (const h of b.head) parts.push(typeof h === 'string' ? h : `${h.ja} ${h.en}`)
        for (const r of b.rows) for (const c of r) parts.push(typeof c === 'string' ? c : `${c.ja} ${c.en}`)
        break
    }
  }
  return parts.join('\n').toLowerCase()
}

function Block({ block }: { block: ManualBlock }) {
  const { tl } = useI18n()
  const cell = (c: ManualCell) => (typeof c === 'string' ? c : tl(c))
  switch (block.kind) {
    case 'p':
      return <p className="text-sm leading-relaxed text-slate-300">{tl(block.text)}</p>
    case 'h3':
      return <h3 className="pt-1 text-[13px] font-semibold tracking-wide text-accent-400">{tl(block.text)}</h3>
    case 'ul':
      return (
        <ul className="list-disc space-y-1.5 pl-5 text-sm leading-relaxed text-slate-300 marker:text-slate-600">
          {block.items.map((i, n) => (
            <li key={n}>{tl(i)}</li>
          ))}
        </ul>
      )
    case 'ol':
      return (
        <ol className="list-decimal space-y-1.5 pl-5 text-sm leading-relaxed text-slate-300 marker:text-slate-500">
          {block.items.map((i, n) => (
            <li key={n}>{tl(i)}</li>
          ))}
        </ol>
      )
    case 'note':
      return (
        <p className="rounded-md border border-accent-400/30 bg-accent-500/10 px-3 py-2 text-[13px] leading-relaxed text-accent-200">
          {tl(block.text)}
        </p>
      )
    case 'code':
      return (
        <pre className="scroll-thin overflow-auto rounded-md bg-ink-950 p-3 font-mono text-[11px] leading-relaxed text-slate-300">
          {block.text}
        </pre>
      )
    case 'table':
      return (
        <div className="scroll-thin overflow-x-auto">
          <table className="tbl">
            <thead>
              <tr>
                {block.head.map((h, n) => (
                  <th key={n} scope="col">
                    {cell(h)}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {block.rows.map((r, ri) => (
                <tr key={ri}>
                  {r.map((c, ci) => (
                    <td key={ci} className={ci === 0 ? 'font-medium text-slate-200' : 'text-slate-400'}>
                      {cell(c)}
                    </td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )
  }
}

export default function Manual() {
  const { t, tl, intl } = useI18n()
  const [query, setQuery] = useState('')

  const q = query.trim().toLowerCase()
  const shown = useMemo(
    () => (q === '' ? manualSections : manualSections.filter((s) => sectionHaystack(s).includes(q))),
    [q],
  )

  const updated = new Date(manualUpdatedAt).toLocaleDateString(intl, {
    year: 'numeric',
    month: 'short',
    day: 'numeric',
  })

  return (
    <div className="space-y-4">
      <div className="card p-4">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <h1 className="text-lg font-bold tracking-wide text-slate-100">{t('manual.title')}</h1>
            <p className="mt-0.5 text-xs text-slate-500">{t('manual.subtitle')}</p>
            <p className="mt-1 font-mono text-[11px] text-slate-600">{t('manual.updated', { date: updated })}</p>
          </div>
          <button className="btn btn-ghost no-print" onClick={() => window.print()}>
            {t('manual.print')}
          </button>
        </div>

        <div className="no-print mt-3 flex flex-wrap items-center gap-2">
          <input
            className="field w-full max-w-sm"
            placeholder={t('manual.searchPh')}
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            aria-label={t('manual.searchAria')}
            type="search"
          />
          {q !== '' && (
            <span className="badge bg-ink-700 text-slate-400">
              {t('manual.matchCount', { n: shown.length, total: manualSections.length })}
            </span>
          )}
        </div>
        <p className="mt-2 text-[11px] text-slate-600">{t('manual.langNote')}</p>
      </div>

      <div className="grid gap-4 lg:grid-cols-[13rem_minmax(0,1fr)]">
        <nav aria-label={t('manual.toc')} className="manual-toc hidden lg:block">
          <div className="sticky top-0 space-y-1">
            <div className="mb-2 text-[11px] font-semibold uppercase tracking-widest text-slate-500">{t('manual.toc')}</div>
            {manualSections.map((s) => {
              const visible = shown.some((x) => x.id === s.id)
              return (
                <a
                  key={s.id}
                  href={`#manual-${s.id}`}
                  className={`flex items-center gap-2 rounded-md px-2.5 py-1.5 text-[13px] transition ${
                    visible ? 'text-slate-400 hover:bg-ink-800 hover:text-slate-200' : 'text-slate-700 line-through'
                  }`}
                >
                  <span className="w-4 text-center" aria-hidden="true">
                    {s.icon}
                  </span>
                  {tl(s.title)}
                </a>
              )
            })}
          </div>
        </nav>

        <div className="space-y-4">
          {shown.length === 0 && (
            <div className="card p-10 text-center text-sm text-slate-500">{t('manual.empty')}</div>
          )}

          {shown.map((s) => (
            <section key={s.id} id={`manual-${s.id}`} className="card scroll-mt-4 p-4">
              <h2 className="mb-3 flex items-center gap-2 text-sm font-semibold tracking-wide text-slate-100">
                <span className="text-accent-400" aria-hidden="true">
                  {s.icon}
                </span>
                {tl(s.title)}
              </h2>
              <div className="space-y-3">
                {s.blocks.map((b, i) => (
                  <Block key={i} block={b} />
                ))}
              </div>
            </section>
          ))}
        </div>
      </div>
    </div>
  )
}
