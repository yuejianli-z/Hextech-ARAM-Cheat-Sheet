"""Regression coverage for the advisor's bounded player input and worker generation."""
import io
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import Mock, patch

if not any(Path(entry).name == 'vision' for entry in sys.path if entry):
    sys.path.insert(0, str(Path(__file__).parent / 'src'))
import live_advisor as advisor


class AdvisorMemoryTests(unittest.TestCase):
    def test_no_other_players_or_event_history_in_advisor_payload(self):
        spell = {'D':{'rawDisplayName':'GeneratedTip_Spell_Augment_Demo_DisplayName'}}
        live = {'activePlayer':{'riotId':'A', 'abilities':{'unused':0}},
                'events':{'Events':['event history']*2000},
                'allPlayers':[{'riotId':'B', 'championName':'Other'},
                              {'riotId':'A', 'championName':'安妮', 'rawChampionName':'game_Annie',
                               'summonerSpells':spell, 'items':[1,2,3]}]}
        worker = Mock()
        worker.query.side_effect = lambda *args: {'candidates':[]}
        req = dict(offerScope=('one','Annie',1), gt=1, lv=3, slots=[['A'],['B'],['C']])
        with patch.object(advisor,'open',return_value=io.StringIO(
                '{"heroes":[{"id":1,"name":"安妮","alias":"Annie"}]}')), \
                patch.object(advisor,'fetch_live',side_effect=[live, None, None]):
            send = advisor.make_advise_fn(worker)
            self.assertEqual(send(req)['heroId'], 1)
            self.assertEqual(send(req)['heroId'], 1)
            self.assertIsNone(send(dict(req,offerScope=('two','Annie',1)))['heroId'])
        payloads = [json.loads(call.args[1])['liveData'] for call in worker.query.call_args_list]
        self.assertEqual(payloads[0], {'activePlayer':{'riotId':'A'}, 'allPlayers':[
            {'riotId':'A','rawChampionName':'game_Annie','championName':'安妮','summonerSpells':spell}]})
        self.assertEqual(payloads[1], payloads[0])
        self.assertIsNone(payloads[2])
        self.assertEqual(len(live['allPlayers']), 2)
        self.assertIn('events', live)

    def test_generation_tracks_atomic_changes_and_comparison_packs(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(advisor, 'PROBE', Path(tmp)), \
                patch.object(advisor, 'MVP', tmp):
            folder = Path(tmp)/'data-updates-v2'
            reviews = folder/'period-reviews'
            reviews.mkdir(parents=True)
            (Path(tmp)/'data').mkdir()
            def change(op):
                before = advisor.stats_revision()
                op()
                after = advisor.stats_revision()
                self.assertNotEqual(before, after)
                self.assertEqual(after, advisor.stats_revision())
            for file in (folder/'active.json', folder/'previous.json', reviews/'16.24.json',
                         Path(tmp)/'data'/'previous-period.json'):
                change(lambda: file.write_text('{}'))
                # Same-length replacement: a new file still invalidates the cached worker.
                tmpfile = file.with_suffix('.tmp')
                tmpfile.write_text('[]')
                change(lambda: tmpfile.replace(file))
                change(file.unlink)
            before = advisor.stats_revision()
            (folder/'history.json').write_text('{}')
            (folder/'status.json').write_text('{}')
            self.assertEqual(before, advisor.stats_revision())


if __name__ == '__main__':
    unittest.main()
