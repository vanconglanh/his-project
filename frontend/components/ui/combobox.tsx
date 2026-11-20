"use client"

import * as React from "react"
import { Popover as PopoverPrimitive } from "@base-ui/react/popover"
import { CheckIcon, ChevronDownIcon, Loader2Icon, SearchIcon } from "lucide-react"

import { cn } from "@/lib/utils"

export interface ComboboxOption {
  value: string
  label: string
}

interface ComboboxProps {
  id?: string
  options: ComboboxOption[]
  /** Gia tri hien tai (code). Neu khong khop option nao -> hien gia tri tho lam nhan tam. */
  value: string
  onValueChange: (value: string) => void
  placeholder?: string
  searchPlaceholder?: string
  emptyText?: string
  loading?: boolean
  disabled?: boolean
  invalid?: boolean
  className?: string
}

// Gioi han so dong render de danh sach hang nghin muc van muot.
const MAX_RENDER = 200

function normalize(s: string) {
  return s
    .normalize("NFD")
    .replace(/[̀-ͯ]/g, "")
    .replace(/đ/g, "d")
    .replace(/Đ/g, "D")
    .toLowerCase()
}

/** Combobox tim kiem duoc (khong dau), dung Popover cua Base UI. */
export function Combobox({
  id,
  options,
  value,
  onValueChange,
  placeholder = "Chọn...",
  searchPlaceholder = "Tìm kiếm...",
  emptyText = "Không có kết quả",
  loading,
  disabled,
  invalid,
  className,
}: ComboboxProps) {
  const [open, setOpen] = React.useState(false)
  const [query, setQuery] = React.useState("")

  const selected = options.find((o) => o.value === value)
  const display = selected?.label ?? (value || "")

  const filtered = React.useMemo(() => {
    const q = normalize(query.trim())
    const list = q ? options.filter((o) => normalize(o.label).includes(q)) : options
    return list
  }, [options, query])
  const shown = filtered.slice(0, MAX_RENDER)

  return (
    <PopoverPrimitive.Root
      open={open}
      onOpenChange={(o) => {
        setOpen(o)
        if (!o) setQuery("")
      }}
    >
      <PopoverPrimitive.Trigger
        id={id}
        disabled={disabled}
        aria-invalid={invalid || undefined}
        className={cn(
          "flex h-8 w-full items-center justify-between gap-1.5 rounded-lg border border-input bg-transparent py-2 pr-2 pl-2.5 text-sm whitespace-nowrap transition-colors outline-none select-none focus-visible:border-ring focus-visible:ring-3 focus-visible:ring-ring/50 disabled:cursor-not-allowed disabled:opacity-50 aria-invalid:border-destructive dark:bg-input/30",
          className
        )}
      >
        <span className={cn("line-clamp-1 flex-1 text-left", !display && "text-muted-foreground")}>
          {display || placeholder}
        </span>
        {loading ? (
          <Loader2Icon className="size-4 shrink-0 animate-spin text-muted-foreground" />
        ) : (
          <ChevronDownIcon className="size-4 shrink-0 text-muted-foreground" />
        )}
      </PopoverPrimitive.Trigger>
      <PopoverPrimitive.Portal>
        <PopoverPrimitive.Positioner side="bottom" align="start" sideOffset={4} className="isolate z-50">
          <PopoverPrimitive.Popup
            initialFocus
            className="w-(--anchor-width) min-w-56 origin-(--transform-origin) overflow-hidden rounded-lg bg-popover text-popover-foreground shadow-md ring-1 ring-foreground/10 outline-none"
          >
            <div className="flex items-center gap-2 border-b px-2.5">
              <SearchIcon className="size-4 shrink-0 text-muted-foreground" />
              <input
                autoFocus
                value={query}
                onChange={(e) => setQuery(e.target.value)}
                placeholder={searchPlaceholder}
                aria-label={searchPlaceholder}
                className="h-9 w-full bg-transparent text-sm outline-none placeholder:text-muted-foreground"
              />
            </div>
            <ul role="listbox" className="max-h-64 overflow-y-auto p-1">
              {value && (
                <li>
                  <button
                    type="button"
                    className="w-full rounded-md px-1.5 py-1 text-left text-sm text-muted-foreground hover:bg-accent"
                    onClick={() => {
                      onValueChange("")
                      setOpen(false)
                    }}
                  >
                    Bỏ chọn
                  </button>
                </li>
              )}
              {shown.length === 0 ? (
                <li className="px-2 py-3 text-center text-sm text-muted-foreground">
                  {loading ? "Đang tải..." : emptyText}
                </li>
              ) : (
                shown.map((o) => (
                  <li key={o.value} role="option" aria-selected={o.value === value}>
                    <button
                      type="button"
                      className={cn(
                        "relative flex w-full items-center rounded-md py-1.5 pr-8 pl-1.5 text-left text-sm hover:bg-accent focus-visible:bg-accent focus-visible:outline-none",
                        o.value === value && "font-medium"
                      )}
                      onClick={() => {
                        onValueChange(o.value)
                        setOpen(false)
                      }}
                    >
                      {o.label}
                      {o.value === value && <CheckIcon className="absolute right-2 size-4" />}
                    </button>
                  </li>
                ))
              )}
              {filtered.length > MAX_RENDER && (
                <li className="px-2 py-1.5 text-center text-xs text-muted-foreground">
                  Còn {filtered.length - MAX_RENDER} mục, gõ thêm để thu hẹp
                </li>
              )}
            </ul>
          </PopoverPrimitive.Popup>
        </PopoverPrimitive.Positioner>
      </PopoverPrimitive.Portal>
    </PopoverPrimitive.Root>
  )
}
