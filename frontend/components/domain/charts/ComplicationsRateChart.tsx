"use client";

import {
  PieChart,
  Pie,
  Cell,
  Tooltip,
  Legend,
  ResponsiveContainer,
} from "recharts";

const COLORS = [
  "var(--chart-1)",
  "var(--chart-2)",
  "var(--chart-3)",
  "var(--chart-4)",
  "var(--chart-5)",
];

interface ComplicationEntry {
  name: string;
  value: number;
}

interface Props {
  data: ComplicationEntry[];
}

export function ComplicationsRateChart({ data }: Props) {
  const rows = data ?? [];
  if (rows.length === 0) {
    return <div className="flex h-[200px] items-center justify-center text-sm text-muted-foreground">Chưa có dữ liệu</div>;
  }
  const total = rows.reduce((s, r) => s + (r.value || 0), 0);
  if (total === 0) {
    return <div className="flex h-[220px] items-center justify-center text-sm text-muted-foreground">Chưa có dữ liệu</div>;
  }

  // Nhãn % đặt GIỮA vành (không ra mép) để không bị cắt/chồng; chỉ hiện khi lát đủ lớn.
  const renderLabel = (props: {
    cx?: number; cy?: number; midAngle?: number; innerRadius?: number; outerRadius?: number; percent?: number;
  }) => {
    const cx = Number(props.cx ?? 0);
    const cy = Number(props.cy ?? 0);
    const midAngle = Number(props.midAngle ?? 0);
    const innerRadius = Number(props.innerRadius ?? 0);
    const outerRadius = Number(props.outerRadius ?? 0);
    const percent = Number(props.percent ?? 0);
    if (!percent || percent < 0.06) return null;
    const RAD = Math.PI / 180;
    const r = innerRadius + (outerRadius - innerRadius) / 2;
    const x = cx + r * Math.cos(-midAngle * RAD);
    const y = cy + r * Math.sin(-midAngle * RAD);
    return (
      <text x={x} y={y} fill="var(--background)" fontSize={10} fontWeight={600}
        textAnchor="middle" dominantBaseline="central">
        {`${(percent * 100).toFixed(0)}%`}
      </text>
    );
  };

  return (
    <ResponsiveContainer width="100%" height={220}>
      <PieChart margin={{ top: 12, right: 8, bottom: 8, left: 8 }}>
        <Pie
          data={rows}
          cx="50%"
          cy="45%"
          innerRadius={46}
          outerRadius={72}
          paddingAngle={3}
          dataKey="value"
          label={renderLabel}
          labelLine={false}
          isAnimationActive={false}
        >
          {rows.map((_, i) => (
            <Cell key={i} fill={COLORS[i % COLORS.length]} />
          ))}
        </Pie>
        <Tooltip formatter={(v) => [Number(v), "Bệnh nhân"]} contentStyle={{ fontSize: 12 }} />
        <Legend iconSize={10} wrapperStyle={{ fontSize: 11 }} />
      </PieChart>
    </ResponsiveContainer>
  );
}
