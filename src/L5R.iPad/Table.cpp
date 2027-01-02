#include "Table.hpp"
#include <algorithm>
#include <cmath>
#include <numbers>
namespace emperor {
// Coordinates in thousandths of viewport height, origin at centre.
// The Metal camera uses the same oblique view and perspective divide.
Point project(Point p, float z) {
    float w = 1 - .00032f * p.y - .0008f * z;
    return {p.x / w, (.89f * p.y - .456f * z) / w};
}
Point unproject(Point s, float z) {
    float y = (s.y * (1 - .0008f * z) + .456f * z) / (.89f + .00032f * s.y);
    return {s.x * (1 - .00032f * y - .0008f * z), y};
}
constexpr float bow = std::numbers::pi_v<float> / 2;
Table::Table() {
    auto add = [&](int i, std::string_view file, float x, float y, float angle = 0) {
        Pose pose{{x, y}, angle};
        cards[i] = {file, pose, pose};
        order[i] = i;
    };
    add(0, "dynasty_back", -468, -228);
    add(1, "oracle-l5r-3636", -202, -228);
    add(2, "oracle-l5r-229", 0, -228);
    add(3, "oracle-l5r-4840", 240, -228, bow);
    add(attachment, "oracle-l5r-9879", -96, 14);
    add(host, "oracle-l5r-521", -96, 60);
    add(6, "oracle-l5r-6855", -410, 65);
    add(7, "fate_back", 410, 65);
    add(8, "oracle-l5r-1045", -150, 327, -.16f);
    add(9, "oracle-l5r-9916", -50, 315, -.052f);
    add(10, "oracle-l5r-6051", 50, 315, .052f);
    add(11, "oracle-l5r-10368", 150, 327, .16f);
}
int Table::hit(Point s) const {
    for (auto it = order.rbegin(); it != order.rend(); ++it) {
        auto a = cards[*it].shown;
        auto p = unproject(s, a.z);
        float x = p.x - a.p.x, y = p.y - a.p.y, c = std::cos(a.angle), b = std::sin(a.angle);
        if (std::abs(x * c + y * b) < width * a.scale / 2 && std::abs(y * c - x * b) < height * a.scale / 2)
            return *it;
    }
    return -1;
}
void Table::down(Point s) {
    cancel();
    active = true;
    dismiss = focus >= 0;
    if (dismiss) {
        focus = -1;
        return;
    }
    start = cursor = s;
    pressed = hit(s);
    held = 0;
}
void Table::move(Point s) {
    cursor = s;
    if (pressed >= 0 && std::hypot(s.x - start.x, s.y - start.y) > 9)
        dragging = true;
}
void Table::up(Point s) {
    if (!active)
        return;
    move(s);
    if (dismiss || focus >= 0) {
        cancel();
        return;
    }
    if (pressed < 0 && std::hypot(s.x - start.x, s.y - start.y) <= 9) {
        auto source = cards[selected >= 0 ? selected : host].shown;
        fireStart = project(source.p, source.z);
        fireEnd = s;
        fireTime = reduced ? 2 : 0;
        selected = -1;
    } else if (pressed >= 0 && !dragging) {
        if (selected == pressed) {
            auto &a = cards[pressed].home.angle;
            // Restore the original fan when straightening a hand card.
            float upright = pressed >= hand ? (pressed - hand - 1.5f) * .106f : 0;
            a = a == bow ? upright : bow;
            selected = -1;
        } else
            selected = pressed;
    }
    cancel();
}
void Table::cancel() {
    pressed = -1;
    active = dragging = dismiss = false;
}
Pose Table::target(int i) const {
    auto a = cards[i].home;
    // Open the fan around a picked card. Neighbours stay reachable.
    int pick = pressed >= hand ? pressed : selected;
    if (focus < 0 && i >= hand && pick >= hand && i != pick)
        a.p.x += i < pick ? -43 : 43;
    if (focus >= 0) {
        bool pair = focus == host || focus == attachment;
        if (i == focus || (pair && (i == host || i == attachment))) {
            // Centre the enlarged scans in the camera.
            float z = 100;
            return {unproject({pair ? (i == host ? 241.f : -241.f) : 0.f, 0}, z), 0, z, 0,
                    pair ? 2.7f : 3.35f};
        }
    } else if (i == pressed && dragging) {
        float z = reduced ? 0 : 85;
        a.p = unproject({std::clamp(cursor.x, -510.f, 510.f), std::clamp(cursor.y - 52, -330.f, 330.f)}, z);
        a.z = z;
        a.tilt = reduced ? 0 : std::clamp((cursor.x - start.x) * .0006f, -.17f, .17f);
    } else if (i == selected || i == pressed) {
        a.z = reduced ? 0 : 32;
        if (i >= hand) {
            a.p.y -= 64;
            if (a.angle != bow)
                a.angle = 0;
        }
    }
    return a;
}
void Table::tick(float dt) {
    if (pressed >= 0 && !dragging && (held += dt) >= .42f) {
        focus = pressed;
        pressed = -1;
    }
    fireTime = reduced ? 2 : fireTime + dt;
    for (int i = 0; i < count; ++i) {
        auto &a = cards[i].shown;
        auto b = target(i);
        float t = reduced ? 1 : 1 - std::exp(-dt * (dragging ? 40 : 20));
        auto follow = [t](float &v, float goal) { v += (goal - v) * t; };
        follow(a.p.x, b.p.x);
        follow(a.p.y, b.p.y);
        follow(a.z, b.z);
        follow(a.angle, b.angle);
        follow(a.tilt, b.tilt);
        follow(a.scale, b.scale);
        order[i] = i;
    }
    auto rank = [&](int i) { return cards[i].shown.z + (i == pressed ? 200 : i == selected ? 1 : 0); };
    std::sort(order.begin(), order.end(),
              [&](int i, int j) { return rank(i) == rank(j) ? i < j : rank(i) < rank(j); });
}
} // namespace emperor
