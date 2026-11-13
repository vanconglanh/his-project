import { AppSidebar } from "@/components/layout/AppSidebar";
import { AppTopbar } from "@/components/layout/AppTopbar";
import { DashboardOverview } from "./(dashboard)/_components/DashboardOverview";
import { HomeGate } from "./(dashboard)/_components/HomeGate";

export default function HomePage() {
  return (
    <div className="flex h-screen overflow-hidden">
      <AppSidebar />
      <div className="flex flex-1 flex-col overflow-hidden">
        <AppTopbar />
        <main className="flex-1 overflow-y-auto p-6">
          <HomeGate>
            <DashboardOverview />
          </HomeGate>
        </main>
      </div>
    </div>
  );
}
