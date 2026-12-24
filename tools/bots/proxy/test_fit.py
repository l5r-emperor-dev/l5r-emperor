"""Numerical and split checks for the campaign fitter. No replay data required."""
import math
import unittest

import fit
import restraint
import joint


def option(f, raw=False, hist=False):
    return dict(raw=raw, hist=raw or hist, eq=raw or hist, accepted=True, score=0., f=f)


def sample(fold, a, b):
    return dict(fold=fold, options=[a, b], hard=dict(raw=False, hist=False, eq=False))


class ConditionalLogitTests(unittest.TestCase):
    def tearDown(self):
        fit.DATA.clear()

    def test_derivative_and_minimum(self):
        rows = [([[(0, 1.3), (1, -4)], [(1, .2)], [(0, -1.7)]], 1)] * 100
        w = [-.1, .3]
        _, gradient = fit.loss_grad(w, rows, 2.)
        for i, g in enumerate(gradient):
            left, right = w.copy(), w.copy()
            left[i] -= 1e-5
            right[i] += 1e-5
            difference = fit.loss_grad(right, rows, 2.)[0] - fit.loss_grad(left, rows, 2.)[0]
            self.assertAlmostEqual(g, difference / 2e-5, places=5)
        weights, _ = fit.fit(rows, len(w), 2.)
        self.assertLess(max(map(abs, fit.loss_grad(weights, rows, 2.)[1])), 1e-4)

    def test_step_scaling_keeps_the_same_penalty(self):
        # Adding a common high-magnitude feature changes no conditional probability.
        rows = [([[(0, 100.), (1, 1.)], [(0, 100.)]], 0)] * 70
        self.assertEqual(fit.inverse_diagonal(rows, 2, 2.), [.5, 1 / 19.5])
        weights, _ = fit.fit(rows, 2, 2.)
        self.assertAlmostEqual(weights[0], 0.)
        # At the optimum the derivative of summed log loss balances L2 * weight.
        self.assertAlmostEqual(70 / (1 + math.exp(weights[1])), 2 * weights[1], places=4)

    def test_passes_and_missing_label(self):
        opts = [option({}, hist=True), option({}, raw=True), option({})]
        self.assertEqual(fit.label(opts), 1)
        self.assertEqual(fit.label(opts[:1]), 0)
        self.assertIsNone(fit.label(opts[2:]))
        self.assertAlmostEqual(fit.log_score([0, 0, 0], opts), math.log(2 / 3))
        self.assertAlmostEqual(fit.log_score([0, 0, 0], opts, "raw"), math.log(1 / 3))
        self.assertEqual(fit.log_score([0, 0, 1e4], opts), fit.FLOOR)
        self.assertEqual(fit.log_score([], []), fit.FLOOR)

    def test_pass_probability_sums_both_verbs_and_ignores_labels(self):
        opts = [option({"move.pass": 1}), option({"move.passAllBattles": 1}), option({}, raw=True)]
        weights = {"move.pass": math.log(2)}
        self.assertAlmostEqual(restraint.pass_probability(opts, weights), .75)
        opts[0]["accepted"] = False
        opts[1]["hist"] = True
        self.assertAlmostEqual(restraint.pass_probability(opts, weights), .75)

    def test_leave_all_games_of_one_stronghold_out(self):
        a = sample("A", option({}), option({"f": 1}, raw=True))
        b = sample("B", option({"g": 1}, raw=True), option({}))
        # Every row from B is invisible, even for feature discovery or calibration.
        fit.DATA["action"] = [a] * 60 + [b] * 59
        _, model = fit.train(("B", 2.))
        self.assertEqual(set(model["action"]["weights"]), {"f"})
        self.assertGreater(model["action"]["weights"]["f"], 0.)
        _, sparse = fit.train(("A", 2.))
        self.assertFalse(sparse["action"]["weights"])
        self.assertEqual(fit.evaluate(a, sparse["action"])[0], 0)
        b["options"][0].update(score=100, raw=False, hist=False)
        self.assertEqual(fit.train(("B", 2.))[1], model)

    def test_collective_assignment_probability(self):
        row = sample("A", option({"move.pass": 1}), option({"sent": .3}, raw=True))
        row.update(context="attack", type="attack")
        row["options"].append(option({"sent": .1}))
        model = dict(weights={"move.pass": .4, "sent": 1.}, temperature=1.)
        flat, before = fit.evaluate(row, model)
        grouped, after = fit.evaluate(row, model, True)
        self.assertEqual((flat, grouped), (0, 1))
        self.assertEqual(before["likelihood"], after["likelihood"])

    def test_joint_effect_pool_ignores_labels(self):
        def menu():
            base = {"move.useAbility": 1, "source.Personality": 1, "effect.Bow": 1}
            return [option({"move.pass": 1}), option(dict(base, **{"target.force": .5})),
                    option(dict(base, **{"target.force": 1.})), option({"move.equip": 1})]
        first, second = menu(), menu()
        second[1].update(hist=True, raw=True, accepted=False)
        joint.augment(first)
        joint.augment(second)
        self.assertEqual([o["f"] for o in first], [o["f"] for o in second])
        self.assertAlmostEqual(first[0]["f"]["menu.groups"], math.log2(3))
        self.assertEqual(first[1]["f"]["pool.size"], 1.)
        self.assertEqual(first[1]["f"]["within.Bow.target.force"], .5)
        self.assertNotIn("pool.size", first[3]["f"])

    def test_intervention_preserves_group_mass_despite_many_targets(self):
        options = [option({"move.pass": 1}), option({"move.passAllBattles": 1})] + [
            option({"move.useAbility": 1}) for _ in range(10)]
        model = dict(intervention={"intercept": math.log(1.5)}, conservative=False)
        scores = [1000.] * len(options)
        self.assertEqual(fit.intervene(options, scores, model), 2)
        exp = [math.exp(s) for s in scores]
        self.assertAlmostEqual(sum(exp[2:]) / sum(exp), .6)
        model["conservative"] = True
        self.assertEqual(fit.intervene(options, [0.] * len(options), model), 0)
        self.assertIsNone(fit.intervene(options[2:], [0.] * 10, model))
        self.assertEqual(fit.intervention_features(options)[1], fit.intervention_features(options[:3])[1])

    def test_rejection_cannot_rerank(self):
        row = sample("A", option({"f": 1}), option({}, raw=True))
        model = dict(weights={"f": 2.}, temperature=1.)
        self.assertEqual(fit.evaluate(row, model)[0], 0)
        row["options"][0]["accepted"] = False
        pick, metrics = fit.evaluate(row, model)
        self.assertEqual((pick, metrics["invalid"], metrics["hist"]), (0, 1, 0))


if __name__ == "__main__":
    unittest.main()
