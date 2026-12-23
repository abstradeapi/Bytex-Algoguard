#!/usr/bin/env python3
"""Render docs/architecture.png — a clean system architecture diagram for the README."""
from PIL import Image, ImageDraw, ImageFont

W, H = 1900, 1150
BG = (250, 251, 253)
INK = (28, 33, 44)
MUTED = (96, 106, 122)
ACCENT = (37, 99, 235)
RISK = (220, 38, 38)
EXEC = (5, 150, 105)
BOX = (255, 255, 255)
BORDER = (203, 213, 225)


def font(size, bold=False):
    candidates = [
        "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf" if bold
        else "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
        "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf" if bold
        else "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
    ]
    for path in candidates:
        try:
            return ImageFont.truetype(path, size)
        except OSError:
            continue
    return ImageFont.load_default()


img = Image.new("RGB", (W, H), BG)
d = ImageDraw.Draw(img)

F_TITLE = font(40, True)
F_SUB = font(20)
F_BOX_T = font(24, True)
F_BOX = font(17)
F_SMALL = font(15)
F_LABEL = font(16, True)


def box(x, y, w, h, title, lines, border=BORDER, title_color=INK, fill=BOX, radius=14, width=3):
    d.rounded_rectangle([x, y, x + w, y + h], radius=radius, fill=fill, outline=border, width=width)
    d.text((x + 20, y + 14), title, font=F_BOX_T, fill=title_color)
    ty = y + 14 + 34
    for line in lines:
        d.text((x + 20, ty), line, font=F_BOX, fill=MUTED)
        ty += 24


def arrow(x1, y1, x2, y2, color=ACCENT, width=4, label=None):
    d.line([(x1, y1), (x2, y2)], fill=color, width=width)
    # arrowhead
    import math
    ang = math.atan2(y2 - y1, x2 - x1)
    size = 14
    p1 = (x2 - size * math.cos(ang) + size * 0.55 * math.sin(ang),
          y2 - size * math.sin(ang) - size * 0.55 * math.cos(ang))
    p2 = (x2 - size * math.cos(ang) - size * 0.55 * math.sin(ang),
          y2 - size * math.sin(ang) + size * 0.55 * math.cos(ang))
    d.polygon([(x2, y2), p1, p2], fill=color)
    if label:
        # Place the label above the arrow's midpoint, offset slightly to avoid the box edges.
        mid_x = (x1 + x2) / 2
        mid_y = (y1 + y2) / 2
        if abs(y2 - y1) < 20:
            d.text((mid_x - 40, mid_y - 30), label, font=F_LABEL, fill=color)
        else:
            d.text((mid_x + 12, mid_y - 12), label, font=F_LABEL, fill=color)


# Header
d.text((60, 40), "Bytex AlgoGuard", font=F_TITLE, fill=INK)
d.text((60, 92), "Deterministic execution engine + real-time risk circuit breaker for BYTEX strategies",
       font=F_SUB, fill=MUTED)

# Strategy layer
box(610, 150, 680, 110, "BYTEX Core Strategy",
    ["Emits ParentOrderRequest (symbol, side, qty, duration, slice interval)"],
    border=ACCENT, title_color=ACCENT)

# AlgoGuard outer container
d.rounded_rectangle([90, 330, 1810, 800], radius=20, fill=(239, 246, 255), outline=ACCENT, width=4)
d.text((120, 348), "BYTEX AlgoGuard", font=font(28, True), fill=ACCENT)

# Execution engine
box(130, 410, 740, 350, "Algorithmic Execution Engine",
    ["TWAP Slice Scheduler        — deterministic, IClock-driven",
     "Iceberg Display Refresher   — visible slice refresh on fill",
     "Anti-Front-Run Jitter       — quantity + interval randomisation",
     "Adaptive Limit Pricer       — top-of-book, passive or crossing",
     "",
     "AlgoId · slice count · realized VWAP"],
    border=EXEC, title_color=EXEC)

# Risk guard
box(1030, 410, 740, 350, "Real-Time Risk Guard",
    ["Arrival Price Benchmark    — pinned at first observed mid",
     "Slippage Monitor           — VWAP vs arrival in bps",
     "Pre-Trade Gate             — projected slippage per sub-order",
     "Net Exposure / Delta Guard — portfolio-level limit",
     "Circuit Breaker / HaltAll  — cancel all + block new + optional flatten",
     "",
     "Event: RiskBreached → Log → HaltAll"],
    border=RISK, title_color=RISK)

# flow strategy -> algoguard
arrow(950, 260, 950, 326, label="ParentOrderRequest")
arrow(500, 326, 500, 260, label="ticks / fills", color=MUTED)

# flow execution -> risk
arrow(880, 585, 1020, 585, color=RISK, label="sub-orders")

# Venue adapters
box(90, 880, 540, 170, "Binance Spot Testnet  /api/v3",
    ["HMAC-SHA256 signed REST", "order status polling → fills"],
    border=(180, 83, 9), title_color=(180, 83, 9))
box(680, 880, 540, 170, "Binance Futures Testnet  /fapi/v1",
    ["HMAC-SHA256 signed REST", "testnet.binancefuture.com"],
    border=(180, 83, 9), title_color=(180, 83, 9))
box(1270, 880, 540, 170, "Bybit V5 Testnet  /v5",
    ["X-BAPI-SIGN header scheme", "api-testnet.bybit.com"],
    border=(180, 83, 9), title_color=(180, 83, 9))

arrow(500, 760, 360, 876, color=ACCENT)
d.text((140, 820), "approved sub-orders", font=F_LABEL, fill=ACCENT)
arrow(950, 760, 950, 876, color=ACCENT)
arrow(1400, 760, 1540, 876, color=ACCENT)

# Evaluation side panel (left)
d.text((120, 420 - 110), "", font=F_SMALL, fill=MUTED)

# footer
d.text((60, 1085),
       "Deterministic: all timing reads from IStrategyContext.Clock — identical tick sequences produce identical "
       "sub-order schedules in backtest and live.",
       font=F_SMALL, fill=MUTED)

img.save("/home/boxd/bytex-algoguard/docs/architecture.png")
print("wrote docs/architecture.png")
