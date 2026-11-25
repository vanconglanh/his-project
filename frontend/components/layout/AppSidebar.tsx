"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useTranslations } from "next-intl";
import { useEffect } from "react";
import { PanelLeftClose, PanelLeftOpen, Building2 } from "lucide-react";
import { cn } from "@/lib/utils";
import { useUiStore } from "@/lib/stores/ui-store";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { NAV_GROUPS, type NavItemConfig } from "@/lib/config/nav-items";
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from "@/components/ui/tooltip";
import { Button } from "@/components/ui/button";
import { Separator } from "@/components/ui/separator";

/** Auto-collapse sidebar on tablet widths (<1024px) */
function useTabletCollapse() {
  const { setSidebarCollapsed } = useUiStore();

  useEffect(() => {
    function check() {
      // BM-79: collapse ở <1024px, ẩn hoàn toàn ở <640px (mobile)
      if (window.innerWidth < 1024) {
        setSidebarCollapsed(true);
      }
    }
    check();
    window.addEventListener("resize", check);
    return () => window.removeEventListener("resize", check);
  }, [setSidebarCollapsed]);
}

export function AppSidebar() {
  const t = useTranslations("Nav");
  const pathname = usePathname();
  const { sidebarCollapsed, toggleSidebar } = useUiStore();
  const { has, hasAny, roles } = usePermissions();
  useTabletCollapse();

  function isActive(href: string) {
    if (href === "/") return pathname === "/";
    return pathname.startsWith(href);
  }

  function isItemVisible(item: NavItemConfig): boolean {
    // BM-104: ẩn mục khỏi menu của vai trò liệt kê (dù vai trò có permission API).
    if (item.hideForRoles && item.hideForRoles.some((r) => roles.includes(r))) return false;
    if (!item.permissions || item.permissions.length === 0) return true;
    return hasAny(item.permissions);
  }

  return (
    <aside
      className={cn(
        // BM-79: ẩn sidebar hoàn toàn ở màn hình rất hẹp (<640px) để tránh vỡ layout
        "flex flex-col border-r bg-card transition-all duration-300 shrink-0",
        "hidden sm:flex",
        sidebarCollapsed ? "w-16" : "w-60"
      )}
    >
      {/* Logo */}
      <div className="flex h-16 items-center justify-center border-b px-3 shrink-0">
        {sidebarCollapsed ? (
          <Building2 className="h-6 w-6 text-primary shrink-0" />
        ) : (
          /* eslint-disable-next-line @next/next/no-img-element */
          <img src="/brand/diab-logo.svg" alt="diaB" className="h-9 w-auto" />
        )}
      </div>

      {/* Nav */}
      <nav
        className="flex-1 overflow-y-auto overflow-x-hidden py-4 space-y-4"
        aria-label="Điều hướng chính"
        data-tour="sidebar-nav"
      >
        {NAV_GROUPS.map((group) => {
          const visibleItems = group.items.filter((item) => isItemVisible(item));
          if (visibleItems.length === 0) return null;

          return (
            <div key={group.labelVi}>
              {!sidebarCollapsed && (
                <p className="px-3 mb-1 text-xs font-medium text-muted-foreground uppercase tracking-wider">
                  {group.labelVi}
                </p>
              )}
              <ul className="space-y-0.5">
                {visibleItems.map((item) => {
                  const Icon = item.icon;
                  const active = isActive(item.href);
                  const label = t(item.labelKey as Parameters<typeof t>[0]);

                  return (
                    <li key={`${item.href}-${item.labelKey}`}>
                      {sidebarCollapsed ? (
                        <Tooltip>
                          <TooltipTrigger
                            className={cn(
                              "flex h-11 w-full items-center justify-center rounded-md mx-1 transition-colors",
                              active
                                ? "bg-primary text-primary-foreground"
                                : "text-muted-foreground hover:bg-accent hover:text-foreground"
                            )}
                            aria-label={label}
                            render={
                              <Link href={item.href} aria-label={label} />
                            }
                          >
                            <Icon className="h-5 w-5" aria-hidden="true" />
                          </TooltipTrigger>
                          <TooltipContent side="right">{label}</TooltipContent>
                        </Tooltip>
                      ) : (
                        <Link
                          href={item.href}
                          className={cn(
                            "flex h-11 items-center gap-3 rounded-md px-3 mx-1 text-sm font-medium transition-colors",
                            active
                              ? "bg-primary text-primary-foreground"
                              : "text-muted-foreground hover:bg-accent hover:text-foreground"
                          )}
                          aria-current={active ? "page" : undefined}
                        >
                          <Icon className="h-5 w-5 shrink-0" aria-hidden="true" />
                          <span className="truncate">{label}</span>
                        </Link>
                      )}
                    </li>
                  );
                })}
              </ul>
              <Separator className="mt-4" />
            </div>
          );
        })}
      </nav>

      {/* Collapse toggle */}
      <div className="border-t p-2">
        <Button
          variant="ghost"
          size="sm"
          onClick={toggleSidebar}
          className="w-full justify-center gap-2 h-10 font-medium text-foreground"
          aria-label={sidebarCollapsed ? "Mở rộng menu" : "Thu gọn menu"}
        >
          {sidebarCollapsed ? (
            <PanelLeftOpen className="h-5 w-5" aria-hidden="true" />
          ) : (
            <>
              <PanelLeftClose className="h-5 w-5" aria-hidden="true" />
              Thu gọn menu
            </>
          )}
        </Button>
      </div>
    </aside>
  );
}
