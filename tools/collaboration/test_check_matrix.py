"""Keep PR validation complete after the checks were split into parallel jobs (issue #798).

Dropping a shard or part from the Desktop foundation checks matrix would silently stop running those tests, so
this pins the matrix to cover every slice of tools/check.sh exactly once. Text parsing, not PyYAML, which CI does not install.
"""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
WORKFLOW = (ROOT / ".github/workflows/check.yml").read_text(encoding="utf-8")
CHECK_SH = (ROOT / "tools/check.sh").read_text(encoding="utf-8")


def matrix_args():
    return [m.group(1).strip().strip("'\"") for m in re.finditer(r"^\s+args:\s*(.*)$", WORKFLOW, re.M)]


class CheckMatrixTests(unittest.TestCase):
    def test_every_slice_runs_exactly_once(self):
        args = matrix_args()
        self.assertEqual(len(args), len(set(args)), f"duplicate matrix entry: {args}")
        # The Mac job (its own job since issue #1458) runs everything; the client job runs the native client.
        mac = WORKFLOW[WORKFLOW.index("  verify-mac:"):]
        self.assertRegex(mac, r"run: bash tools/check\.sh\n", "the Mac job runs the full check, with no argument")
        self.assertIn("name: verify (macos-local)", mac, "route-mac finds past Studio timeouts by this job name")
        self.assertIn("--client-only", args)
        self.assertIn("--part quick", args)
        self.assertIn("--part registration", args)
        for part in ("core", "ai"):
            shards = sorted(a for a in args if a.startswith(f"--part {part} "))
            parsed = [re.fullmatch(rf"--part {part} --shard (\d+)/(\d+)(?: --split (\d+))?", a) for a in shards]
            self.assertTrue(all(parsed), f"unreadable {part} shard entry: {shards}")
            counts = {(int(m.group(2)), int(m.group(3) or 1)) for m in parsed}
            self.assertEqual(len(counts), 1, f"{part} shards disagree on N or on --split: {shards}")
            ((n, k),) = counts
            self.assertEqual(sorted(int(m.group(1)) for m in parsed), list(range(1, n + 1)), f"{part} shards must be exactly 1..{n}")
            # --split K runs slice I as the finer shards (I-1)*K+1 .. I*K of N*K (check.sh's run_shards): over the jobs, every finer shard once.
            self.assertIn('sub="$(( (shard_i - 1) * split + j ))/$(( shard_n * split ))"', CHECK_SH)
            finer = sorted((i - 1) * k + j for i in range(1, n + 1) for j in range(1, k + 1))
            self.assertEqual(finer, list(range(1, n * k + 1)), f"{part}: the split jobs must cover shards 1..{n * k} exactly once")

    def test_every_matrix_part_is_known_to_check_sh(self):
        for arg in matrix_args():
            m = re.match(r"--part (\w+)", arg)
            if m:
                self.assertRegex(CHECK_SH, rf"\b{m.group(1)}\b.*\)", f"check.sh does not know part {m.group(1)}")

    def test_full_run_starts_every_stage(self):
        # The Mac job's full run starts its stages in the background (issue #805); one left out would silently stop running.
        full_run = CHECK_SH[CHECK_SH.index("rm -f artifacts/checks/stage-*.log"):]
        for stage in ("python run_python_tests", "small test_small_projects", "client test_client"):
            self.assertIn(f"start_stage {stage}", full_run)
        for project, name in (("L5R.Core.Tests", "core"), ("L5R.AI.Tests", "ai")):
            self.assertIn(f'start_stage "{name}-$i" test_dotnet_project {project} --shard "$i/$shards"', full_run)
        self.assertIn("for ((i = 1; i <= shards; i++)); do", full_run)

    def test_unquoted_matrix_args_reach_check_sh_as_words(self):
        # A quoted "$CHECK_ARGS" would hand '--part core --shard 1/2' over as ONE argument and every split job would exit 2.
        self.assertRegex(WORKFLOW, r"bash tools/check\.sh \$CHECK_ARGS(\s|$)")

    def test_the_mac_job_does_not_run_on_a_push_to_main(self):
        # Issue #1458: a merge's run on main must not hold the only Mac runner while pull requests wait for it.
        for job in ("  route-mac:", "  verify-mac:"):
            body = WORKFLOW[WORKFLOW.index(job):]
            condition = re.search(r"^    if: (.*)$", body, re.M).group(1)
            self.assertNotIn("push", condition)
            self.assertIn("github.event_name == 'pull_request' && github.event.pull_request.head.repo.full_name == github.repository", condition)

    def test_only_the_client_job_needs_the_godot_files(self):
        # The rules jobs skip what only Godot reads; the client job must keep every file (the Mac job has no sparse checkout at all).
        self.assertNotIn("sparse-checkout", WORKFLOW[WORKFLOW.index("  verify-mac:"):])
        start = WORKFLOW.index("include:")
        matrix = WORKFLOW[start:WORKFLOW.index("    runs-on:", start)]
        entries = {}
        for chunk in matrix.split("- os: ")[1:]:
            entries[chunk.split()[0]] = chunk
        client_only = ("!/assets/ui/", "!/src/L5R.Client/Art/", "!*.import", "!*.uid")
        self.assertIn("windows-2022-client", entries)
        for name, text in entries.items():
            rules_job = name.startswith("windows-2022-") and name != "windows-2022-client"
            for pattern in client_only:
                if rules_job:
                    self.assertIn(pattern, text, f"{name} should skip {pattern}")
                else:
                    self.assertNotIn(pattern, text, f"{name} needs {pattern}")


if __name__ == "__main__":
    unittest.main()
