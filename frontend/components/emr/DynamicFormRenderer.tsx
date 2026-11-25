"use client";

import { Fragment, useMemo, useState } from "react";
import { ChevronDown } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { Label } from "@/components/ui/label";
import { Checkbox } from "@/components/ui/checkbox";
import { RadioGroup, RadioGroupItem } from "@/components/ui/radio-group";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { IcdMultiField } from "./IcdMultiField";
import { cn } from "@/lib/utils";
import type { EmrFormField, EmrFormSchema, EmrFormValues } from "@/lib/api/types";

interface DynamicFormRendererProps {
  schema: EmrFormSchema;
  values: EmrFormValues;
  onChange: (key: string, value: unknown) => void;
  readOnly?: boolean;
  className?: string;
  /** BM-64: khi true, highlight các trường required còn trống bằng viền đỏ */
  showRequiredErrors?: boolean;
}

/**
 * BM-64: Kiểm tra xem tất cả trường required đã được điền chưa.
 * Chỉ validate trường có required=true — trường không có dấu * không bắt buộc.
 * BM-70: cũng kiểm tra trường số có min/max vượt ngưỡng y tế.
 */
export function validateRequiredFields(schema: EmrFormSchema, values: EmrFormValues): string[] {
  const missing = schema
    .filter((f) => f.required)
    .filter((f) => {
      const v = values?.[f.key];
      if (v === undefined || v === null || v === "") return true;
      if (Array.isArray(v) && v.length === 0) return true;
      return false;
    })
    .map((f) => f.label || f.key);

  const outOfRange = schema
    .filter((f) => f.type === "number" && (f.min !== undefined || f.max !== undefined))
    .filter((f) => {
      const v = values?.[f.key];
      if (typeof v !== "number") return false;
      if (f.min !== undefined && v < f.min) return true;
      if (f.max !== undefined && v > f.max) return true;
      return false;
    })
    .map((f) => `${f.label || f.key} (ngoài khoảng hợp lý)`);

  return [...missing, ...outOfRange];
}

interface NormalizedOption {
  value: string;
  label: string;
}

const UNGROUPED = "__ungrouped__";

function normalizeOptions(field: EmrFormField): NormalizedOption[] {
  if (!field.options) return [];
  return field.options.map((opt) =>
    typeof opt === "string" ? { value: opt, label: opt } : opt
  );
}

/**
 * Render form động theo schema (EmrFormSchema) — dùng chung cho:
 * - Màn khám bệnh: bác sĩ nhập structured_values theo template.structured_json
 * - Hiển thị lại bệnh án đã lưu/ký: readOnly, schema = schema_snapshot của bản ghi
 * - Preview trong màn admin quản lý mẫu bệnh án
 *
 * Thứ tự hiển thị = thứ tự phần tử trong mảng schema. Field được nhóm theo
 * field.group (field không có group xếp vào 1 khối không tiêu đề, hiển thị trước).
 */
export function DynamicFormRenderer({
  schema,
  values,
  onChange,
  readOnly = false,
  className,
  showRequiredErrors = false,
}: DynamicFormRendererProps) {
  const groups = useMemo(() => {
    const order: string[] = [];
    const map = new Map<string, EmrFormField[]>();
    for (const field of schema) {
      const key = field.group?.trim() || UNGROUPED;
      if (!map.has(key)) {
        map.set(key, []);
        order.push(key);
      }
      map.get(key)!.push(field);
    }
    return order.map((key) => ({ key, title: key === UNGROUPED ? null : key, fields: map.get(key)! }));
  }, [schema]);

  if (!schema || schema.length === 0) return null;

  return (
    <div className={cn("min-w-0 space-y-4", className)}>
      {groups
        .filter((group) => group.fields.length > 0)
        .map((group) => (
          <GroupCard
            key={group.key}
            groupKey={group.key}
            title={group.title}
            fields={group.fields}
            values={values}
            onChange={onChange}
            readOnly={readOnly}
            showRequiredErrors={showRequiredErrors}
          />
        ))}
    </div>
  );
}

/** Đếm số mục đã nhập trong 1 field (checklist = số option đã chọn). */
function countFilled(field: EmrFormField, v: unknown): number {
  switch (field.type) {
    case "checklist":
      return Array.isArray(v) ? v.length : 0;
    case "checkbox":
      return v === true ? 1 : 0;
    case "number":
      return typeof v === "number" || (typeof v === "string" && v !== "") ? 1 : 0;
    default:
      return typeof v === "string" && v.trim() !== "" ? 1 : 0;
  }
}

function GroupCard({
  groupKey,
  title,
  fields,
  values,
  onChange,
  readOnly,
  showRequiredErrors,
}: {
  groupKey: string;
  title: string | null;
  fields: EmrFormField[];
  values: EmrFormValues;
  onChange: (key: string, value: unknown) => void;
  readOnly: boolean;
  showRequiredErrors: boolean;
}) {
  const [open, setOpen] = useState(true);
  const bodyId = `emr-group-${groupKey.replace(/\s+/g, "-")}`;
  const filled = fields.reduce((sum, f) => sum + countFilled(f, values?.[f.key]), 0);

  const body = (
    <div className="grid grid-cols-1 gap-x-4 gap-y-4 sm:grid-cols-2">
      {fields.map((field) => (
        <FieldRenderer
          key={field.key}
          field={field}
          value={values?.[field.key]}
          onChange={(value) => onChange(field.key, value)}
          readOnly={readOnly || !!field.readOnly}
          showError={showRequiredErrors && !!field.required && (
            values?.[field.key] === undefined || values?.[field.key] === null ||
            values?.[field.key] === "" ||
            (Array.isArray(values?.[field.key]) && (values[field.key] as unknown[]).length === 0)
          )}
        />
      ))}
    </div>
  );

  return (
    <section className="min-w-0 overflow-hidden rounded-lg border bg-card text-card-foreground">
      {title && (
        <button
          type="button"
          onClick={() => setOpen((o) => !o)}
          aria-expanded={open}
          aria-controls={bodyId}
          className="flex min-h-11 w-full items-center gap-2 px-4 py-2.5 text-left outline-none transition-colors hover:bg-muted/50 focus-visible:ring-[3px] focus-visible:ring-ring/50"
        >
          <ChevronDown
            aria-hidden="true"
            className={cn(
              "size-4 shrink-0 text-muted-foreground transition-transform",
              !open && "-rotate-90"
            )}
          />
          <span className="min-w-0 flex-1 break-words text-sm font-semibold text-foreground">
            {title}
          </span>
          {filled > 0 && (
            <Badge variant="secondary" aria-label={`${filled} mục đã nhập`}>
              {filled}
            </Badge>
          )}
        </button>
      )}
      {(open || !title) && (
        <div id={bodyId} className={cn("min-w-0 px-4 pb-4", title ? "border-t pt-4" : "pt-4")}>
          {body}
        </div>
      )}
    </section>
  );
}

function FieldRenderer({
  field,
  value,
  onChange,
  readOnly,
  showError = false,
}: {
  field: EmrFormField;
  value: unknown;
  onChange: (value: unknown) => void;
  readOnly: boolean;
  // BM-64: highlight viền đỏ khi trường required chưa điền và đã cố save
  showError?: boolean;
}) {
  const colSpan = field.colSpan ?? (field.type === "textarea" || field.type === "checklist" ? 2 : 1);
  const inputId = `emr-field-${field.key}`;

  return (
    <div className={cn("min-w-0 space-y-1.5 [&_input]:w-full", colSpan === 2 && "sm:col-span-2")}>
      {field.type !== "checkbox" && field.label !== "" && (
        <Label htmlFor={inputId} className={showError ? "text-destructive" : undefined}>
          {field.label}
          {field.required && <span className="ml-0.5 text-destructive">*</span>}
        </Label>
      )}

      {field.type === "text" && (
        <Input
          id={inputId}
          value={typeof value === "string" ? value : ""}
          onChange={(e) => onChange(e.target.value)}
          readOnly={readOnly}
          disabled={readOnly}
          aria-required={field.required}
        />
      )}

      {field.type === "number" && (
        <div className="space-y-1">
          <div className="flex items-center gap-2">
            <Input
              id={inputId}
              type="number"
              value={typeof value === "number" || typeof value === "string" ? value : ""}
              onChange={(e) => onChange(e.target.value === "" ? undefined : Number(e.target.value))}
              readOnly={readOnly}
              disabled={readOnly}
              aria-required={field.required}
              min={field.min}
              max={field.max}
              className="flex-1"
            />
            {field.unit && <span className="shrink-0 text-sm text-muted-foreground">{field.unit}</span>}
          </div>
          {/* BM-70: cảnh báo khi giá trị ngoài khoảng hợp lý về y tế */}
          {!readOnly && typeof value === "number" && (
            (field.min !== undefined && value < field.min) ||
            (field.max !== undefined && value > field.max)
          ) && (
            <p className="text-xs text-amber-600 dark:text-amber-400">
              {field.plausibleHint ?? `Giá trị ngoài khoảng hợp lý${field.min !== undefined ? ` (${field.min}` : ""}${field.max !== undefined ? `–${field.max}` : ""}${field.unit ? ` ${field.unit}` : ""})`}
            </p>
          )}
        </div>
      )}

      {field.type === "textarea" && field.icdPicker && (
        <IcdMultiField inputId={inputId} value={value} onChange={onChange} readOnly={readOnly} />
      )}

      {field.type === "textarea" && !field.icdPicker && (
        <Textarea
          id={inputId}
          value={typeof value === "string" ? value : ""}
          onChange={(e) => onChange(e.target.value)}
          readOnly={readOnly}
          disabled={readOnly}
          aria-required={field.required}
          placeholder={field.placeholder}
          rows={field.readOnly && typeof value === "string" ? Math.max(3, value.split("\n").length + 1) : undefined}
          className="min-h-[88px]"
        />
      )}

      {field.type === "date" && (
        <Input
          id={inputId}
          type="date"
          value={typeof value === "string" ? value : ""}
          onChange={(e) => onChange(e.target.value)}
          readOnly={readOnly}
          disabled={readOnly}
          aria-required={field.required}
        />
      )}

      {field.type === "select" && (
        <Select
          value={typeof value === "string" ? value : ""}
          onValueChange={(v) => onChange(v)}
          disabled={readOnly}
        >
          <SelectTrigger id={inputId} aria-required={field.required}>
            <SelectValue placeholder="Chọn..." />
          </SelectTrigger>
          <SelectContent>
            {normalizeOptions(field).map((opt) => (
              <SelectItem key={opt.value} value={opt.value}>
                {opt.label}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
      )}

      {field.type === "checkbox" && (
        <div className="flex min-h-9 items-center gap-2">
          <Checkbox
            id={inputId}
            checked={value === true}
            onCheckedChange={(checked) => onChange(checked === true)}
            disabled={readOnly}
          />
          <Label htmlFor={inputId} className="cursor-pointer font-normal">
            {field.label}
            {field.required && <span className="ml-0.5 text-destructive">*</span>}
          </Label>
        </div>
      )}

      {field.type === "radio" && (
        <RadioGroup
          value={typeof value === "string" ? value : ""}
          onValueChange={(v) => onChange(v)}
          className="grid w-full grid-cols-2 gap-x-3 gap-y-2 sm:grid-cols-3"
          disabled={readOnly}
        >
          {normalizeOptions(field).map((opt) => (
            <Fragment key={opt.value}>
              <div className="flex min-w-0 items-start gap-2">
                <RadioGroupItem
                  value={opt.value}
                  id={`${inputId}-${opt.value}`}
                  disabled={readOnly}
                  className="mt-0.5 shrink-0"
                />
                <Label htmlFor={`${inputId}-${opt.value}`} className="min-w-0 cursor-pointer break-words font-normal leading-snug">
                  {opt.label}
                </Label>
              </div>
            </Fragment>
          ))}
        </RadioGroup>
      )}

      {field.type === "checklist" && (
        <div className="grid w-full grid-cols-2 gap-x-3 gap-y-2 sm:grid-cols-3">
          {normalizeOptions(field).map((opt) => {
            const arr = Array.isArray(value) ? (value as string[]) : [];
            const checked = arr.includes(opt.value);
            return (
              <div key={opt.value} className="flex min-w-0 items-start gap-2">
                <Checkbox
                  id={`${inputId}-${opt.value}`}
                  checked={checked}
                  disabled={readOnly}
                  className="mt-0.5 shrink-0"
                  onCheckedChange={(v) => {
                    const next = v === true
                      ? [...arr, opt.value]
                      : arr.filter((x) => x !== opt.value);
                    onChange(next);
                  }}
                />
                <Label htmlFor={`${inputId}-${opt.value}`} className="min-w-0 cursor-pointer break-words font-normal leading-snug">
                  {opt.label}
                </Label>
              </div>
            );
          })}
        </div>
      )}

      {/* BM-64: chỉ hiện lỗi cho trường required chưa điền (dấu *) */}
      {showError && (
        <p className="text-xs text-destructive">Trường này là bắt buộc</p>
      )}
    </div>
  );
}
