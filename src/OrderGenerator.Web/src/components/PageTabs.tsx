import type { KeyboardEvent } from 'react'

export interface PageTab<T extends string> {
  id: T
  label: string
}

interface PageTabsProps<T extends string> {
  tabs: readonly PageTab<T>[]
  selected: T
  onSelect: (id: T) => void
  label: string
}

/** The tab of each panel is `tab-<id>` and controls `panel-<id>`. Arrows, Home and End move between tabs. */
export function PageTabs<T extends string>({ tabs, selected, onSelect, label }: PageTabsProps<T>) {
  function handleKeyDown(event: KeyboardEvent<HTMLButtonElement>, index: number) {
    const last = tabs.length - 1
    const target = {
      ArrowRight: index === last ? 0 : index + 1,
      ArrowLeft: index === 0 ? last : index - 1,
      Home: 0,
      End: last,
    }[event.key]
    if (target === undefined) {
      return
    }
    event.preventDefault()
    onSelect(tabs[target].id)
    document.getElementById(`tab-${tabs[target].id}`)?.focus()
  }

  return (
    <div className="tabs" role="tablist" aria-label={label}>
      {tabs.map((tab, index) => (
        <button
          key={tab.id}
          type="button"
          role="tab"
          id={`tab-${tab.id}`}
          aria-selected={tab.id === selected}
          aria-controls={`panel-${tab.id}`}
          tabIndex={tab.id === selected ? 0 : -1}
          onClick={() => onSelect(tab.id)}
          onKeyDown={(event) => handleKeyDown(event, index)}
        >
          {tab.label}
        </button>
      ))}
    </div>
  )
}
