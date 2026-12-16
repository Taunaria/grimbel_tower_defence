import unittest

from offline import SOURCES, check_plan


class BudgetTests(unittest.TestCase):
    def setUp(self):
        self.plan = {
            "budget": {"manifest": {"max_credits": 500, "stop_if_estimate_unknown": True},
                       "unknown_pricing": [], "estimated_total": 120},
            "assets": [
                {"asset_id": name, "stages": [
                    {"op": "generation.image_to_model", "source_fingerprints": {"primary": sha},
                     "estimated_credits": 40, "status": "planned"},
                    {"op": "common.task_wait", "estimated_credits": 0, "status": "planned"},
                    {"op": "common.download_outputs", "estimated_credits": 0, "status": "planned"},
                ]} for name, sha in SOURCES.items()
            ]
        }

    def test_limit_with_reservations(self):
        check_plan(self.plan, 350, 30)
        with self.assertRaises(ValueError):
            check_plan(self.plan, 350, 31)

    def test_no_negative_credit(self):
        with self.assertRaises(ValueError):
            check_plan(self.plan, -1, 400)

    def test_unknown_price(self):
        self.plan["budget"]["estimated_total"] = None
        with self.assertRaises(ValueError):
            check_plan(self.plan)

    def test_unknown_stage_even_with_total(self):
        self.plan["assets"][0]["stages"][0]["estimated_credits"] = None
        with self.assertRaises(ValueError):
            check_plan(self.plan)

    def test_reference_missing(self):
        self.plan["assets"][1]["stages"][0]["source_fingerprints"] = None
        with self.assertRaises(ValueError):
            check_plan(self.plan)

    def test_stop_required(self):
        self.plan["budget"]["manifest"]["stop_if_estimate_unknown"] = False
        with self.assertRaises(ValueError):
            check_plan(self.plan)
