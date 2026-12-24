"""Reproduce a missing client endpoint without saving any personal fields."""
import json
import sys
import tempfile
import time
import unittest
from pathlib import Path
from unittest.mock import patch

sys.path.append(str(Path(__file__).parent/'src'))
import game_states as gs
import league_draft_log as logs


class DraftLogTest(unittest.TestCase):
    def setUp(self):
        temp=self.enterContext(tempfile.TemporaryDirectory())
        self.path=Path(temp)/'client.log'
        self.reader=logs.DraftLog(gs._parse_draft)
        self.enterContext(patch.object(logs,'locate',return_value=self.path))
        self.enterContext(patch.object(gs,'_client_log',self.reader))
        self.enterContext(patch.object(gs,'_lcu_client_presence',return_value=(2,)))
        self.enterContext(patch.dict(gs._pt_cache,league_client_pids=(1,)))
        self.enterContext(patch.dict(gs._champ))
        self.phase=self.enterContext(patch.object(gs,'lcu_phase',return_value=None))
        self.tracker=gs.ChampSelectTracker()
        self.write("rcp-be-lol-gameflow| GameflowStateMachine LogStateEntry:OnEnterChampSelect 'Gameflow::ChampSelect'")

    def write(self,line,ending=True):
        with self.path.open('ab') as f:
            f.write(b'000035.001|   OKAY|    '+line.encode()+ (b'\n' if ending else b''))

    def session(self,hero,cell=7,ending=True):
        row=dict(myTeam=[dict(cellId=5,championId=53),dict(cellId=7,championId=hero,gameName='hidden')],
                 localPlayerCellId=cell,benchEnabled=True,benchChampions=[dict(championId=29)],
                 allowSubsetChampionPicks=True,actions=[[dict(actorCellId=7,type='pick',completed=bool(hero))]])
        self.write('rcp-be-lol-champ-select| /lol-champ-select/v1/session: '+json.dumps(row),ending)

    def queued_select(self, mode='KIWI', custom=False, create=True, ready=True, refresh=None):
        self.write("rcp-be-lol-gameflow| GameflowStateMachine LogStateEntry:OnEnterQueue 'Gameflow::Matchmaking'")
        self.write('rcp-be-lol-gameflow| UpdateQueueData: '+json.dumps(dict(gameMode=mode, isCustom=custom)))
        if ready:
            self.write("rcp-be-lol-gameflow| GameflowStateMachine LogStateEntry:OnEnterReadyCheck 'Gameflow::ReadyCheck'")
        if refresh:
            self.write('rcp-be-lol-gameflow| UpdateQueueData: '+json.dumps(dict(gameMode=refresh, isCustom=False)))
        if create:
            self.write("rcp-be-lol-champ-select| Creating champ select session.")
        self.write("rcp-be-lol-gameflow| GameflowStateMachine LogStateEntry:OnEnterChampSelect 'Gameflow::ChampSelect'")

    def test_live_kiwi_previews_only_visible_titles_before_session(self):
        self.assertIsNone(self.tracker.poll())  # Attach before the new game.
        self.queued_select()
        with patch.object(gs,'_refresh_champions',side_effect=AssertionError('No champion yet')):
            event=self.tracker.poll()
        self.assertIsNone(event['heroId'])
        d=event['draft']
        self.assertTrue(d['initialSelectionPending'] and d['readInitialTitles'] and d['initialPreview'])
        self.assertTrue(0 < d['initialPreviewUntil']-time.time() <= logs._PREVIEW_SECONDS)
        self.assertTrue({'bench','team','selfChampionId','initialChoices'}.isdisjoint(d))
        self.assertIsNone(self.tracker.poll())
        # Even with no IDs or team rows the session must replace the preview.
        self.session(0)
        self.assertNotIn('initialPreview',self.tracker.poll()['draft'])
        self.session(901)
        self.assertEqual(self.tracker.poll()['heroId'],901)

    def test_startup_nonkiwi_custom_and_incomplete_sequences_never_preview(self):
        self.queued_select()
        self.assertIsNone(self.tracker.poll())
        for options in (dict(mode='ARAM'),dict(custom=True),dict(create=False),dict(ready=False),
                        dict(refresh='ARAM'),dict(mode='ARAM',refresh='KIWI')):
            with self.subTest(options=options):
                self.queued_select(**options)
                self.assertIsNone(self.tracker.poll())
        self.queued_select()
        with patch.object(gs,'_lcu_client_presence',return_value=(7,)):
            self.assertIsNone(self.tracker.poll())

    def test_late_create_can_only_confirm_a_pending_kiwi_game(self):
        self.tracker.poll()
        self.queued_select(create=False, refresh='KIWI')
        self.assertIsNone(self.tracker.poll())
        self.write("rcp-be-lol-champ-select| Creating champ select session.")
        self.assertTrue(self.tracker.poll()['draft']['initialPreview'])
        self.queued_select(create=False)
        self.session(901)
        self.write("rcp-be-lol-champ-select| Creating champ select session.")
        self.assertEqual(self.tracker.poll()['heroId'],901)

    def test_preview_expires_even_if_log_stops_and_session_always_wins(self):
        self.tracker.poll()
        self.queued_select()
        deadline=self.tracker.poll()['draft']['initialPreviewUntil']
        self.reader.poll((1,),(2,),now=deadline)
        self.assertIsNone(self.reader.draft)
        self.assertIsNone(self.tracker.poll())
        self.queued_select()
        self.assertIsNotNone(self.tracker.poll())
        self.session(11,cell=4)
        self.assertIsNone(self.tracker.poll())
        self.queued_select()
        self.assertIsNotNone(self.tracker.poll())
        self.write('rcp-be-lol-champ-select| Deleting champ select session.')
        self.assertIsNone(self.tracker.poll())
        self.queued_select()
        self.assertIsNotNone(self.tracker.poll())
        self.phase.return_value='ChampSelect'
        with patch.object(gs,'lcu_draft',return_value={'selfChampionId':11}):
            self.assertEqual(self.tracker.poll()['heroId'],11)
        self.phase.return_value=None
        self.assertIsNone(self.tracker.poll())

    def test_initial_pick_swap_and_exit(self):
        self.session(0)
        start=self.tracker.poll()
        self.assertIsNone(start['heroId'])
        self.assertTrue(start['draft']['readInitialTitles'])
        self.assertNotIn('hidden',str(start))
        for hero in (23,11):
            self.session(hero)
            item=self.tracker.poll()
            self.assertEqual((item['heroId'],item['draft']['bench'],item['source']),(hero,[29],'client-log-champ-select'))
            self.assertIsNone(self.tracker.poll())
        self.write("rcp-be-lol-gameflow| GameflowStateMachine LogStateEntry:OnGameStart 'Gameflow::GameStart'")
        self.session(53)
        self.assertIsNone(self.tracker.poll())
        self.assertIsNone(self.tracker.key)
        self.assertIsNone(self.reader.draft)

    def test_no_stale_log_no_ambiguous_owner_or_self(self):
        self.session(23,cell=4)
        self.assertIsNone(self.tracker.poll())
        self.session(11)
        self.assertEqual(self.tracker.poll()['heroId'],11)
        self.reader.poll((1,),(2,),now=time.time()+120)
        self.assertIsNone(self.reader.draft)
        self.reader.poll((1,3),(2,))
        self.assertIsNone(self.reader.draft)
        self.assertIsNone(self.reader.owner)

    def test_partial_and_bad_lines(self):
        self.session(11,ending=False)
        self.assertIsNone(self.tracker.poll())
        with self.path.open('ab') as f:
            f.write(b'\n')
        self.assertEqual(self.tracker.poll()['heroId'],11)
        self.write('rcp-be-lol-champ-select| /lol-champ-select/v1/session: {invalid')
        self.assertIsNone(self.tracker.poll())
        self.session(23)
        self.write('rcp-be-lol-champ-select| Deleting champ select session.')
        self.assertIsNone(self.tracker.poll())

    def test_live_client_always_wins(self):
        self.session(23)
        self.phase.return_value='Lobby'
        self.assertIsNone(self.tracker.poll())
        self.phase.return_value='ChampSelect'
        with patch.object(gs,'lcu_draft',return_value={'selfChampionId':11}):
            self.assertEqual(self.tracker.poll()['heroId'],11)
            self.assertEqual(self.tracker.source,'lcu-champ-select')
