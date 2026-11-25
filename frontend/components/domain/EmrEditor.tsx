"use client";

import { useEffect, useRef, useCallback } from "react";
import { useEditor, EditorContent } from "@tiptap/react";
import StarterKit from "@tiptap/starter-kit";
import { Table } from "@tiptap/extension-table";
import { TableRow } from "@tiptap/extension-table-row";
import { TableCell } from "@tiptap/extension-table-cell";
import { TableHeader } from "@tiptap/extension-table-header";
import Image from "@tiptap/extension-image";
import Placeholder from "@tiptap/extension-placeholder";
import {
  Bold,
  Italic,
  List,
  ListOrdered,
  Quote,
  TableIcon,
  ImageIcon,
  Undo,
  Redo,
  Heading1,
  Heading2,
  Minus,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { Separator } from "@/components/ui/separator";
import { cn } from "@/lib/utils";
import { useSaveEmrDraft } from "@/lib/hooks/use-emr";
import { format } from "date-fns";
import { vi } from "date-fns/locale";

interface Props {
  encounterId: string;
  initialContent?: Record<string, unknown>;
  /** Chỉ đọc (đã ký số HOẶC người dùng không có quyền sửa / lượt khám chưa bắt đầu) */
  isSigned?: boolean;
  /** Bệnh án THỰC SỰ đã ký số — chỉ khi true mới hiện dòng "đã được ký số". Mặc định = isSigned. */
  signedBanner?: boolean;
  /** sentValues = structuredValues da gui trong lan luu nay */
  onSaved?: (savedAt: Date, sentValues?: Record<string, unknown>) => void;
  templateId?: string;
  /** Giá trị form có cấu trúc (structured_json của template) — gửi kèm khi lưu nháp (§5.8.1) */
  structuredValues?: Record<string, unknown>;
  /**
   * BM-64: callback được gọi TRƯỚC khi lưu (manual hoặc auto).
   * Trả về true → cho phép lưu; false → chặn và hiện lỗi.
   */
  onBeforeSave?: () => boolean;
  /** HIS-006: goi khi nguoi dung sua noi dung editor (de danh dau "chua luu"). */
  onDirty?: () => void;
  /** HIS-006: editor gan ham luu vao ref nay de nut "Lưu" chung tren header goi. */
  saveRef?: React.MutableRefObject<(() => Promise<boolean>) | null>;
  /** Ham tu luu (khong bat buoc o required), goi boi bo dem 30s cua bieu mau. */
  autoSaveRef?: React.MutableRefObject<(() => Promise<void>) | null>;
  /**
   * O ghi noi dung tu do da bo (Cam, 25/11/2026): khong cho soan, chi giu lai de
   * luu nguyen noi dung cu. Chi hien (chi doc) khi benh an cu co noi dung that.
   */
  legacyOnly?: boolean;
}

export function EmrEditor({
  encounterId,
  initialContent,
  isSigned,
  signedBanner,
  onSaved,
  templateId,
  structuredValues,
  onBeforeSave,
  onDirty,
  saveRef,
  autoSaveRef,
  legacyOnly,
}: Props) {
  const onDirtyRef = useRef(onDirty);
  useEffect(() => {
    onDirtyRef.current = onDirty;
  });
  const saveDraft = useSaveEmrDraft(encounterId);
  const lastSavedRef = useRef<Date | null>(null);
  const autoSaveTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null);
  // BUG-01/BUG-02 (mat du lieu benh an): onUpdate cua useEditor duoc tao 1 LAN luc
  // mount nen setTimeout auto-save bat duoc `triggerAutoSave` STALE (capture
  // structuredValues = {} luc moi mount, truoc khi emr data ve). 30s sau auto-save
  // ghi structured_values = {} -> mutation invalidate -> useEmr refetch tra {} ->
  // EmrTabPanel reset structuredValues ve {} -> mat sach du lieu da nhap; nut "Luu
  // nhap" sau do gui tiep {}. Fix: goi auto-save qua REF luon tro ham MOI NHAT.
  const triggerAutoSaveRef = useRef<() => void>(() => {});

  const editor = useEditor({
    extensions: [
      StarterKit,
      Table.configure({ resizable: true }),
      TableRow,
      TableCell,
      TableHeader,
      Image,
      // UX FIX: mac dinh Placeholder chi hien o dong dang co con tro (option
      // showOnlyCurrent = true) -> sau khi chon mau benh an (nhieu tieu de +
      // nhieu dong noi dung trong xen ke), cac dong trong KHONG dang duoc focus
      // nhin nhu khoang trang chet, khong ro co the bam vao de go -> nguoi dung
      // tuong nhu "khong thay con tro". Tat showOnlyCurrent de MOI dong trong
      // deu hien placeholder cung luc, khong chi dong dang go.
      Placeholder.configure({
        showOnlyCurrent: false,
        placeholder: ({ node }) =>
          node.type.name === "heading" ? "Tiêu đề mục..." : "Ghi nội dung bệnh án...",
      }),
    ],
    content: initialContent ?? { type: "doc", content: [] },
    editable: !isSigned && !legacyOnly,
    onUpdate: ({ editor: ed, transaction }) => {
      if (isSigned || legacyOnly) return;
      // HIS-006: chi danh dau "chua luu" khi nguoi dung THUC SU sua (editor dang focus + doc doi),
      // khong tinh lan nap noi dung tu server/mau luc mo trang.
      if (transaction.docChanged && ed.isFocused) onDirtyRef.current?.();
      if (autoSaveTimerRef.current) clearTimeout(autoSaveTimerRef.current);
      autoSaveTimerRef.current = setTimeout(() => {
        triggerAutoSaveRef.current();
      }, 30_000);
    },
  });

  useEffect(() => {
    if (editor && initialContent && !editor.isDestroyed) {
      // Nap noi dung tu server/mau KHONG tinh la nguoi dung sua (khong danh dau dirty).
      editor.commands.setContent(initialContent, { emitUpdate: false });
    }
  }, [initialContent, editor]);

  // BM-66: editable chỉ được đặt 1 lần khi khởi tạo useEditor; nếu isSigned
  // thay đổi sau khi emr data load về (ví dụ ban đầu undefined -> false -> true)
  // editor vẫn giữ editable cũ -> vùng soạn bị khoá dù chưa ký (hoặc vẫn cho
  // sửa dù đã ký). setEditable() đồng bộ trạng thái mỗi khi isSigned thay đổi.
  useEffect(() => {
    if (editor && !editor.isDestroyed) {
      editor.setEditable(!isSigned && !legacyOnly, false);
    }
  }, [editor, isSigned, legacyOnly]);

  useEffect(() => {
    return () => {
      if (autoSaveTimerRef.current) clearTimeout(autoSaveTimerRef.current);
    };
  }, []);

  const triggerAutoSave = useCallback(async () => {
    if (!editor || isSigned) return;
    const content_json = editor.getJSON() as Record<string, unknown>;
    const content_html = editor.getHTML();
    await saveDraft.mutateAsync(
      { content_json, content_html, template_id: templateId, structured_values: structuredValues },
      {
        onSuccess: () => {
          lastSavedRef.current = new Date();
          onSaved?.(lastSavedRef.current, structuredValues);
        },
      }
    );
  }, [editor, isSigned, saveDraft, templateId, structuredValues, onSaved]);

  // Luon cap nhat ref tro phien ban triggerAutoSave moi nhat (bat duoc
  // structuredValues/templateId/editor hien tai) de timer auto-save khong dung
  // ban stale -> khong con ghi de structured_values = {} (BUG-01/BUG-02).
  useEffect(() => {
    triggerAutoSaveRef.current = triggerAutoSave;
  }, [triggerAutoSave]);

  // BM-65: Trước đây gọi triggerAutoSave() + mutateAsync() đồng thời → double submit
  // → request đầu tạo record, request sau conflict → báo "thất bại" dù đã lưu được.
  // Fix: chỉ gọi 1 mutateAsync duy nhất, hủy auto-save timer trước.
  // HIS-006: luu bệnh án theo yeu cau cua nut "Lưu" chung tren header (khong con nut
  // "Lưu nháp" rieng trong tab). Tra ve false neu bi chan (thieu truong bat buoc) hoac loi.
  const saveNow = useCallback(async (): Promise<boolean> => {
    if (autoSaveTimerRef.current) clearTimeout(autoSaveTimerRef.current);
    if (!editor || isSigned) return true;
    // BM-64: chặn lưu nếu có trường required chưa điền; onBeforeSave trả false → dừng
    if (onBeforeSave && !onBeforeSave()) return false;
    try {
      await saveDraft.mutateAsync({
        content_json: editor.getJSON() as Record<string, unknown>,
        content_html: editor.getHTML(),
        template_id: templateId,
        structured_values: structuredValues,
      });
      lastSavedRef.current = new Date();
      onSaved?.(lastSavedRef.current, structuredValues);
      return true;
    } catch {
      return false;
    }
  }, [editor, isSigned, onBeforeSave, saveDraft, templateId, structuredValues, onSaved]);

  useEffect(() => {
    if (saveRef) saveRef.current = saveNow;
  }, [saveRef, saveNow]);

  useEffect(() => {
    if (autoSaveRef) autoSaveRef.current = triggerAutoSave;
  }, [autoSaveRef, triggerAutoSave]);

  if (!editor) return null;

  if (legacyOnly) {
    if (!hasLegacyNote(initialContent)) return null;
    return (
      <div className="rounded-lg border bg-muted/30 p-4" data-testid="emr-legacy-note">
        <h3 className="mb-2 text-sm font-semibold">Ghi chú cũ (chỉ đọc)</h3>
        <div className="prose prose-sm max-w-none dark:prose-invert">
          <EditorContent editor={editor} />
        </div>
      </div>
    );
  }

  return (
    <div className="flex flex-col gap-2">
      {/* Toolbar */}
      {!isSigned && (
        <div className="flex flex-wrap items-center gap-1 rounded-md border bg-muted/40 p-1.5">
          <ToolbarButton
            onClick={() => editor.chain().focus().toggleBold().run()}
            active={editor.isActive("bold")}
            title="Đậm"
          >
            <Bold className="h-4 w-4" />
          </ToolbarButton>
          <ToolbarButton
            onClick={() => editor.chain().focus().toggleItalic().run()}
            active={editor.isActive("italic")}
            title="Nghiêng"
          >
            <Italic className="h-4 w-4" />
          </ToolbarButton>
          <Separator orientation="vertical" className="mx-1 h-5" />
          <ToolbarButton
            onClick={() => editor.chain().focus().toggleHeading({ level: 1 }).run()}
            active={editor.isActive("heading", { level: 1 })}
            title="Tiêu đề 1"
          >
            <Heading1 className="h-4 w-4" />
          </ToolbarButton>
          <ToolbarButton
            onClick={() => editor.chain().focus().toggleHeading({ level: 2 }).run()}
            active={editor.isActive("heading", { level: 2 })}
            title="Tiêu đề 2"
          >
            <Heading2 className="h-4 w-4" />
          </ToolbarButton>
          <Separator orientation="vertical" className="mx-1 h-5" />
          <ToolbarButton
            onClick={() => editor.chain().focus().toggleBulletList().run()}
            active={editor.isActive("bulletList")}
            title="Danh sách"
          >
            <List className="h-4 w-4" />
          </ToolbarButton>
          <ToolbarButton
            onClick={() => editor.chain().focus().toggleOrderedList().run()}
            active={editor.isActive("orderedList")}
            title="Danh sách số"
          >
            <ListOrdered className="h-4 w-4" />
          </ToolbarButton>
          <ToolbarButton
            onClick={() => editor.chain().focus().toggleBlockquote().run()}
            active={editor.isActive("blockquote")}
            title="Trích dẫn"
          >
            <Quote className="h-4 w-4" />
          </ToolbarButton>
          <ToolbarButton
            onClick={() => editor.chain().focus().setHorizontalRule().run()}
            title="Kẻ ngang"
          >
            <Minus className="h-4 w-4" />
          </ToolbarButton>
          <Separator orientation="vertical" className="mx-1 h-5" />
          <ToolbarButton
            onClick={() =>
              editor
                .chain()
                .focus()
                .insertTable({ rows: 3, cols: 3, withHeaderRow: true })
                .run()
            }
            title="Chèn bảng"
          >
            <TableIcon className="h-4 w-4" />
          </ToolbarButton>
          <ToolbarButton
            onClick={() => {
              const url = prompt("Nhập URL ảnh:");
              if (url) editor.chain().focus().setImage({ src: url }).run();
            }}
            title="Chèn ảnh"
          >
            <ImageIcon className="h-4 w-4" />
          </ToolbarButton>
          <Separator orientation="vertical" className="mx-1 h-5" />
          <ToolbarButton
            onClick={() => editor.chain().focus().undo().run()}
            disabled={!editor.can().undo()}
            title="Hoàn tác"
          >
            <Undo className="h-4 w-4" />
          </ToolbarButton>
          <ToolbarButton
            onClick={() => editor.chain().focus().redo().run()}
            disabled={!editor.can().redo()}
            title="Làm lại"
          >
            <Redo className="h-4 w-4" />
          </ToolbarButton>
          <div className="ml-auto flex items-center gap-2">
            {lastSavedRef.current && (
              <span className="text-xs text-muted-foreground">
                Đã lưu lúc {format(lastSavedRef.current, "HH:mm", { locale: vi })}
              </span>
            )}
            {saveDraft.isPending && (
              <span className="text-xs text-muted-foreground">Đang lưu...</span>
            )}
          </div>
        </div>
      )}

      {/* Editor area */}
      <div
        className={cn(
          // UX FIX: caret-color mac dinh trung mau chu (currentColor) nen kho
          // thay con tro dang o dau, dac biet khi vua click vao 1 dong trong.
          // Doi sang mau accent (primary) de con tro noi bat, de nhan biet.
          // Bo han vien tinh (border xam/trang luon hien) theo yeu cau user -
          // chi giu vien mau accent luc dang focus (focus-within:ring-2) de
          // van co dau hieu ro dang thao tac o day, khong con vien "chet".
          "min-h-[400px] rounded-md bg-background p-4 prose prose-sm max-w-none dark:prose-invert focus-within:ring-2 focus-within:ring-ring [&_.ProseMirror]:caret-primary [&_.ProseMirror]:min-h-[350px] [&_.ProseMirror_p.is-empty::before]:text-muted-foreground/60 [&_.ProseMirror_p.is-empty::before]:italic",
          isSigned && "bg-muted/30 opacity-80"
        )}
      >
        <EditorContent editor={editor} />
      </div>

      {isSigned && (
        <p className="text-xs text-muted-foreground italic text-center">
          {(signedBanner ?? isSigned)
            ? "Bệnh án đã được ký số — chỉ đọc"
            : "Chỉ đọc — chưa thể chỉnh sửa bệnh án ở trạng thái/quyền hiện tại"}
        </p>
      )}
    </div>
  );
}

/** Co noi dung ngoai tieu de mau (chu trong doan/bang/danh sach, hoac anh). */
export function hasLegacyNote(node?: unknown): boolean {
  if (!node || typeof node !== "object") return false;
  const n = node as { type?: string; text?: string; content?: unknown[] };
  if (n.type === "heading") return false;
  if (n.type === "image") return true;
  if (n.type === "text") return !!n.text?.trim();
  return (n.content ?? []).some(hasLegacyNote);
}

function ToolbarButton({
  children,
  onClick,
  active,
  disabled,
  title,
}: {
  children: React.ReactNode;
  onClick?: () => void;
  active?: boolean;
  disabled?: boolean;
  title?: string;
}) {
  return (
    <Button
      type="button"
      variant={active ? "secondary" : "ghost"}
      size="sm"
      onClick={onClick}
      disabled={disabled}
      title={title}
      className="h-8 w-8 p-0"
      aria-label={title}
    >
      {children}
    </Button>
  );
}
