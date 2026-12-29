"""Offline checks of the production mode gate. No native windows, capture or input."""
import ast
import importlib.util
from pathlib import Path
import unittest
from unittest.mock import Mock

from overlay_policy import DisplayPolicy
from overlay import MatchAssets


class OverlayModeGate(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        # Run the actual mode/observation batch, stopping at the first window query.
        path = Path(importlib.util.find_spec("overlay").origin)
        module = ast.parse(path.read_text(encoding="utf8"), str(path))
        main = next(n for n in module.body if isinstance(n, ast.FunctionDef) and n.name == "main")
        loop = next(n for n in ast.walk(main) if isinstance(n, ast.While)
                    and ast.unparse(n.test) == "not os.path.exists(STOP)")
        helpers = [n for n in main.body if isinstance(n, ast.FunctionDef)
                   and n.name in ("sync_mode", "sync_observations", "withdraw_mode")]
        for func in helpers:
            func.body = [ast.Global(names=n.names) if isinstance(n, ast.Nonlocal) else n for n in func.body]
        once = ast.parse("for _ in range(1): pass").body[0]
        first = next(i for i,n in enumerate(loop.body) if isinstance(n,ast.Assign)
                     and ast.unparse(n.targets[0]) == "front")
        once.body = loop.body[:first+1]
        body = ast.Module(body=helpers+[once], type_ignores=[])
        cls.batch = compile(ast.fix_missing_locations(body), str(path), "exec")

    def setUp(self):
        self.p = DisplayPolicy()
        self.sh = Mock(panel=None, draft_choice=None, mode=None)
        self.sh.choice_glow.detection_pause_at = None
        from perf_runtime import LoopProgress
        self.env = dict(loop_progress=LoopProgress(), policy=self.p, sh=self.sh, last_state=None, state_visit=0,
                        match_assets=MatchAssets(self.p.state),
                        next_settings_check=1000, **{name:Mock() for name in (
                            "guide", "status_badge", "time", "log", "previous_page", "next_page",
                            "game_window", "DraftWindow", "ScoreboardProbe", "pump", "_manual_hold",
                            "state_tail", "advice_tail", "detector_tail", "foreground_target")})

    def step(self, *states, now=100, observations=(), advice=()):
        env = self.env
        env["time"].time.return_value = now
        env["time"].monotonic.return_value = now
        env["state_tail"].read.return_value = states
        env["detector_tail"].read.return_value = observations
        env["advice_tail"].read.return_value = advice
        env["foreground_target"].reset_mock()
        exec(self.batch, env)
        return env["foreground_target"].called

    @staticmethod
    def state(phase="in_game", **fields):
        return dict({"state":phase, "heroId":36, "gameMode":"KIWI", "wall":100}, **fields)

    @staticmethod
    def offer(t=100, mode="KIWI"):
        return dict(event="choice_observation", state="OPEN", t=t, offerId="hand",
                    gameMode=mode, visible_slots=[["甲"],["乙"],["丙"]])

    def test_only_current_kiwi_and_custom_kiwi_allow_each_stage(self):
        for phase in ("champ_select","loading","waiting","in_game","death"):
            for mode in ("ARAM", "CLASSIC", "PRACTICETOOL", "COOP_VS_AI", None, ""):
                self.assertFalse(self.step(self.state(phase, gameMode=mode)))
            self.assertTrue(self.step(self.state(phase, isCustom=True)))
            self.assertTrue(self.step(self.state(phase, isCustom=False)))
        self.assertFalse(self.step(self.state("offline")))
        self.assertFalse(self.step(dict(state="champ_select", wall=100, draft={"bench":[1,2]})))

    def test_stale_or_unknown_state_cannot_be_renewed_by_cards(self):
        for stamp in (87, None, 101, "100", float("nan")):
            self.assertFalse(self.step(self.state(wall=stamp), observations=[self.offer()]))
        self.assertTrue(self.step(self.state(wall=89)))
        self.assertFalse(self.step(now=102, observations=[self.offer(102)]))
        self.assertIsNone(self.p.window)
        self.sh.hide.assert_called_once()
        self.assertFalse(self.step(now=103))
        self.sh.hide.assert_called_once()

    def test_withdraw_releases_all_surfaces_and_rejects_old_offer_on_recovery(self):
        reply = dict(offerId="hand", capturedAt=100, winrate={"rows":[1]})
        self.assertTrue(self.step(self.state(), observations=[self.offer()], advice=[reply]))
        self.assertEqual(self.p.choose(100),"pick")
        self.assertFalse(self.step(self.state(gameMode="ARAM", wall=101), now=101,
                                   observations=[self.offer()], advice=[reply]))
        self.sh.hide.assert_called_once()
        self.env["guide"].hide.assert_called_once()
        self.env["_manual_hold"].close.assert_called_once_with()
        self.env["guide"].book.poll.assert_called_once_with(self.env["guide"],False,None,False)
        self.env["status_badge"].update.assert_called_once_with(None,self.p,101,False)
        for page in ("previous_page", "next_page"):
            self.env[page].sync.assert_called_once_with(False)
        self.assertTrue(self.step(self.state(wall=102), now=102, observations=[self.offer()],advice=[reply]))
        self.assertIsNone(self.p.window)
        self.assertIsNone(self.p.pick)
        self.assertTrue(self.step(now=103,observations=[self.offer(103)],advice=[dict(reply,capturedAt=103)]))
        self.assertEqual(self.p.choose(103),"pick")

    def test_detector_or_advisor_end_and_conflicting_mode_revoke_immediately(self):
        for args in (dict(observations=[{"event":"game_end"}]), dict(advice=[{"event":"game_end"}]),
                     dict(observations=[self.offer(mode="ARAM")])):
            self.assertTrue(self.step(self.state()))
            self.assertFalse(self.step(**args))
            self.assertFalse(self.step(observations=[self.offer()]))

    def test_cards_cannot_open_over_draft_or_loading(self):
        for phase in ("champ_select","loading","waiting"):
            self.assertTrue(self.step(self.state(phase), observations=[self.offer()],
                                      advice=[dict(winrate={"rows":[1]})]))
            self.assertIsNone(self.p.window)
            self.assertEqual(self.p.choose(100),"champ_select" if phase=="champ_select" else "loading")

    def test_late_advice_cannot_create_a_hand_on_its_own(self):
        reply = dict(offerId="previous", capturedAt=98, winrate={"rows":[1]})
        self.assertFalse(self.step(self.state(gameMode="ARAM", wall=99)))
        self.assertTrue(self.step(self.state(), advice=[reply]))
        self.assertIsNone(self.p.pick)
        self.assertIsNone(self.p.choose(100))

    def test_release_once_on_confirmed_lobby_even_if_end_arrives_first(self):
        self.step(self.state(), observations=[{"event":"game_end"}])
        self.sh.release_match_assets.assert_not_called()
        end = self.state("offline", lobbyConfirmed=True)
        self.step(end, end)
        self.step(end)
        self.sh.release_match_assets.assert_called_once_with()
        self.step(self.state("death"))
        self.step(end)
        self.assertEqual(self.sh.release_match_assets.call_count, 2)

    def test_gap_or_reconnecting_is_not_an_end(self):
        self.step(self.state())
        self.step(self.state("death"))
        self.step(self.state("waiting"))
        self.step(self.state("loading"))
        self.step(self.state("offline"))
        self.step(self.state("offline", lobbyConfirmed=True, wall=80))
        self.step(self.state("offline", lobbyConfirmed=True, wall=105))
        self.step(self.state("offline", lobbyConfirmed=1))
        self.step(self.state())
        self.sh.release_match_assets.assert_not_called()

    def test_new_draft_after_lost_lobby_but_not_first_draft(self):
        self.step(self.state("champ_select"))
        self.step(self.state("offline", lobbyConfirmed=True))
        self.sh.release_match_assets.assert_not_called()
        self.step(self.state())
        self.step(now=115)
        self.sh.release_match_assets.assert_not_called()
        self.step(self.state("champ_select",wall=116),now=116)
        self.step(self.state("champ_select",wall=117),now=117)
        self.sh.release_match_assets.assert_called_once_with()

    def test_midgame_attach_waits_for_hidden_panel(self):
        assets = MatchAssets(self.state())
        self.sh.mode = 'pick'
        end = self.state("offline", lobbyConfirmed=True)
        assets.observe(end, 100, self.sh)
        self.sh.release_match_assets.assert_not_called()
        self.sh.mode = None
        assets.observe(end, 100, self.sh)
        self.sh.release_match_assets.assert_called_once_with()
