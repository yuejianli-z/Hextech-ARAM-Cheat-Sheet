"""Anonymous, offline tests for the mode evidence sent to the overlay."""
import io
import json
import unittest
from unittest.mock import patch

import game_states as gs


class ModeConfirmation(unittest.TestCase):
    def read(self, fields, flow=None):
        session = dict(localPlayerCellId=1, myTeam=[dict(cellId=1, championId=36)])
        session.update(fields)
        def serve(req, timeout):
            self.assertEqual(req.get_method(), 'GET')
            data = flow if '/lol-gameflow/' in req.full_url else session
            return io.BytesIO(json.dumps(data).encode())
        with patch.dict(gs._draft, dict(data=None, at=0., phase=None), clear=True), \
             patch.dict(gs._champ), patch.dict(gs._pt_cache), \
             patch.object(gs, '_refresh_champions'), \
             patch.object(gs, '_client_log', gs._LiveDraftLog(gs._parse_draft)), \
             patch.object(gs, 'lcu_phase', return_value='ChampSelect'), \
             patch.object(gs, 'lcu_port_token', return_value=('12345', 'fixture-only')), \
             patch.object(gs._OPENER, 'open', side_effect=serve):
            return gs.champ_select_payload()

    def test_both_queues_and_unknown_mode(self):
        for qid in (2400, 3270, 450, 420, 830, 0, True, None, "2400", 2400.0):
            with self.subTest(queue=qid):
                row = self.read(dict(queueId=qid))
                self.assertEqual(row.get('gameMode') == 'KIWI', type(qid) is int and qid in (2400,3270))
                self.assertNotIn('kiwiConfirmed', row['draft'])
                self.assertNotIn('queueId', row['draft'])

    def test_negative_or_spectating_always_wins(self):
        for fields in (dict(gameMode='ARAM'), dict(gameMode='CLASSIC'), dict(isSpectating=True),
                       dict(isCoopVsAI=True), dict(isTutorial=True), dict(isCustomGame=True)):
            self.assertNotIn('gameMode', self.read(dict(fields, queueId=2400)))

    def test_gameflow_must_confirm_current_phase_and_queue(self):
        session = dict(phase='ChampSelect', gameData=dict(queue=dict(id=3270, gameMode='KIWI', isCustom=True)))
        self.assertEqual(self.read({},session)['gameMode'], 'KIWI')
        self.assertNotIn('gameMode',self.read(dict(queueId=450),session))
        self.assertNotIn('gameMode',self.read({},dict(session,phase='Lobby')))
        self.assertNotIn('gameMode',self.read({},dict(session,gameData={'mapId':12})))
        self.assertNotIn('gameMode',self.read({},dict(session,gameData={'queue':{'id':2400,'gameMode':'ARAM'}})))
        self.assertNotIn('gameMode',self.read({},dict(session,gameData={'queue':[]})))

    def test_future_queue_requires_matching_mode_and_id(self):
        future = dict(phase='ChampSelect',gameData=dict(queue=dict(id=8101, gameMode='KIWI')))
        self.assertEqual(self.read(dict(queueId=8101),future)['gameMode'],'KIWI')
        self.assertNotIn('gameMode', self.read(dict(queueId=8101)))
        self.assertNotIn('gameMode', self.read(dict(queueId=8102),future))

    def test_revoke_even_with_same_draft_and_hero(self):
        event = dict(heroId=36, hero='Mundo', source='fixture', state='champ_select')
        tracker = gs.ChampSelectTracker()
        with patch.object(gs, 'champ_select_payload', side_effect=[
                dict(event, gameMode='KIWI'), event, dict(event, gameMode='KIWI')]):
            self.assertEqual(tracker.poll()['gameMode'],'KIWI')
            self.assertNotIn('gameMode',tracker.poll())
            self.assertEqual(tracker.poll()['gameMode'],'KIWI')

    def test_live_mode_is_rechecked_on_every_sample(self):
        for fields, allowed in ((dict(gameMode='KIWI'), True), (dict(gameMode='ARAM'), False),
                                (dict(gameMode='CLASSIC'),False), (dict(gameMode='KIWI',isSpectating=True),False),
                                (dict(gameMode='KIWI',isCoopVsAI=True),False), (dict(queueId=2400),False)):
            sample = gs.sample_of(dict(gameData=dict(fields, gameTime=4.)))
            self.assertEqual(sample['gameMode']=='KIWI', allowed)
