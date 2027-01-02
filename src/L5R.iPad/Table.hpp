#pragma once
#include <array>
#include <string_view>
namespace emperor {
struct Point {
    float x, y;
};
struct Pose {
    Point p;
    float angle = 0, z = 0, tilt = 0, scale = 1;
};
struct Card {
    std::string_view image;
    Pose home, shown;
};
constexpr float width = 150, height = 210;
Point project(Point p, float z = 0);
Point unproject(Point screen, float z = 0);
struct Table {
    static constexpr int attachment = 4, host = 5, hand = 8, count = 12;
    std::array<Card, count> cards;
    std::array<int, count> order{};
    int selected = -1, focus = -1;
    Point fireStart{}, fireEnd{};
    float fireTime = 2;
    bool reduced = false;
    Table();
    void down(Point screen);
    void move(Point screen);
    void up(Point screen);
    void cancel();
    void tick(float dt);

  private:
    int pressed = -1;
    bool active = false, dragging = false, dismiss = false;
    Point start{}, cursor{};
    float held = 0;
    int hit(Point screen) const;
    Pose target(int i) const;
};
} // namespace emperor
