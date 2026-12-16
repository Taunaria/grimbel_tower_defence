"""GTD #752. Only local planning, never forward arbitrary CLI arguments."""
import argparse
import json
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parent
SOURCES = {
    "Worker": "sha256:2538d232fc851298ab02c67cc650f5f81c14abc95eca988e6a59f3f6b3e812dc",
    "Watchtower": "sha256:835019e7889989331592a9840951bb8697199f93a25b19c46795b23d2a15b418",
    "Wall": "sha256:472ce9edb1561c2deb336e246f51015be2dd774210c48d4d47a791510e239458",
}


def check_plan(plan, spent=0, reserved=0):
    budget = plan["budget"]
    if budget["manifest"] != {"max_credits": 500, "stop_if_estimate_unknown": True}:
        raise ValueError("Pilot budget guards changed")
    if budget["unknown_pricing"] or budget["estimated_total"] is None:
        raise ValueError("Unknown price")
    assets = plan["assets"]
    if [a["asset_id"] for a in assets] != list(SOURCES):
        raise ValueError("Unexpected pilot selection")
    for asset in assets:
        stages = asset["stages"]
        if [s["op"] for s in stages] != [
            "generation.image_to_model", "common.task_wait", "common.download_outputs"
        ] or any(s["status"] != "planned" for s in stages):
            raise ValueError("Unexpected or blocked stage")
        if stages[0]["source_fingerprints"] != {"primary": SOURCES[asset["asset_id"]]}:
            raise ValueError("Missing or changed PNG for " + asset["asset_id"])
        if [s["estimated_credits"] for s in stages] != [40, 0, 0]:
            raise ValueError("Unknown or changed stage price")
    if budget["estimated_total"] != 120:
        raise ValueError("Plan total changed")
    if any(type(n) is not int or n < 0 for n in (spent, reserved)):
        raise ValueError("Expected known non-negative credits")
    if spent + reserved + budget["estimated_total"] > 500:
        raise ValueError("Pilot cap exceeded")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("cli", type=Path)
    parser.add_argument("--spent", type=int, default=0)
    parser.add_argument("--reserved", type=int, default=0)
    args = parser.parse_args()

    def invoke(*command):
        return subprocess.check_output(
            [sys.executable, "-B", str(args.cli.resolve()), *command], cwd=ROOT, text=True
        )

    if invoke("version").strip() != "0.9.2":
        raise ValueError("Recheck plugin version and prices")
    manifest = ["--manifest", "pilot.json"]
    for command in (["validate"], ["plan"], ["pipeline", "validate"]):
        invoke(*command, *manifest)
    options = [*manifest, "--run-dir", "pilot-first", "--json"]
    plan = json.loads(invoke("pipeline", "plan", *options))["plan"]
    check_plan(plan, args.spent, args.reserved)
    dry = json.loads(invoke("pipeline", "run", *options))
    if dry["mode"] != "dry-run" or dry["plan"]["plan_hash"] != plan["plan_hash"]:
        raise ValueError("Dry run disagrees with plan")
    print(json.dumps({"mode": dry["mode"], "plan_hash": plan["plan_hash"],
                      "budget": plan["budget"]}, indent=2))


if __name__ == "__main__":
    main()
