#include "Session.hpp"
#include <algorithm>
#include <cstdlib>
#include <vector>
using namespace emperor::online;
int main() {
    std::vector<uint8_t> report = {'L', '5', 'R', 1, 0, 0, 0, 7, 0, 0, 0, 7, 91};
    report.resize(69);
    report.push_back(content.size());
    report.insert(report.end(), content.begin(), content.end());
    for (size_t n = 0; n < report.size(); ++n)
        if (inspect(std::span(report).first(n)))
            return EXIT_FAILURE;
    report.push_back(99);
    auto matches = [&](Fit f) {
        auto r = inspect(report);
        return r && r->fit == f && r->claimedReferee.front() == 91;
    };
    if (!matches(Fit::same))
        return EXIT_FAILURE;
    report[7] = 8;
    if (!matches(Fit::olderAccepted))
        return EXIT_FAILURE;
    report[11] = 8;
    if (!matches(Fit::gameTooOld))
        return EXIT_FAILURE;
    report[7] = 6;
    if (!matches(Fit::serverTooOld))
        return EXIT_FAILURE;
    report[7] = 7;
    report[70] = 'x';
    if (!matches(Fit::different))
        return EXIT_FAILURE;
    report[0] = 'X';
    if (inspect(report))
        return EXIT_FAILURE;
}
