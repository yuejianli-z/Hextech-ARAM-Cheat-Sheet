"""Trade-column regression tests using physical client coordinates."""
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import Mock,patch
from PIL import ImageColor
from overlay_policy import draft_rail_layout, panel_scale
import draft_attached as da
from draft_sheet_views import team_rank_edges
import overlay


def stats(i):
    return dict(rank=[1, 20, 64, 128, 173][i-1],total=173,games=10000,wr=.51)

def event():
    return dict(heroId=2,draft=dict(selfChampionId=2,team=[
        dict(cellId=i,championId=i+1,isSelf=(i==1)) for i in range(5)]))


class TradeClearance(unittest.TestCase):
    def test_full_rail_needs_actual_space_even_when_available_on_the_right(self):
        for x in (-2560,0,1920):
            mon=dict(left=x,top=-10,width=1920,height=1080)
            for l in [0,319,320,359,360,361,500]:
                rect=(l+x,0,l+1280+x,720)
                mode,at,scale=draft_rail_layout(mon,rect,panel_scale(mon,rect,'client'))
                self.assertEqual(mode,'ranks' if l<360 else 'left')
                if at:
                    self.assertEqual(at,(-360,0))
                    self.assertGreaterEqual(rect[0]+at[0],x)
                self.assertEqual(scale,1.)

    def test_five_rows_centered_clear_of_avatar_trade_and_gutter(self):
        with patch.object(da,'hero_stats',side_effect=stats):
            for w,h in ((800,450),(1024,576),(1226,692),(1280,720),(1366,768),
                        (1528,861),(1536,864),(1600,900),(1920,1080),
                        (2560,1440),(3840,2160)):
                edges=team_rank_edges(w,h)
                xs=[x for x,y in edges]
                self.assertTrue(xs[0]>xs[1]>xs[2]<xs[3]<xs[4])
                image,(l,t)=da.render_team_ranks(event(),w,h)
                self.assertGreater(l,round(148*h/861))
                band=round(45*h/861)
                for j,(x,y) in enumerate(edges):
                    self.assertAlmostEqual(y,(160+j*96)*h/861,delta=1)
                    crop=image.crop((0,y-t-band,image.width,y-t+band))
                    x0,y0,x1,y1=crop.getbbox()
                    self.assertLessEqual(abs(x1+l-x),2)
                    self.assertLessEqual(abs((y0+y1)/2-band),2)
                    self.assertGreater(x0+l,.145*w)
                    inks={rgb[:3] for _,rgb in crop.getcolors(65536)}
                    self.assertIn(ImageColor.getrgb(da.rank_ink(stats(j+1))),inks)
                    self.assertTrue(any(r>190 and g>180 and b>150 for r,g,b in inks))

    def test_missing_data_leaves_hole_and_no_stale_frame(self):
        with patch.object(da,'hero_stats',side_effect=stats):
            ev=event()
            first,at=da.render_team_ranks(ev,1280,720)
            ev['draft']['team'][2]['championId']=None
            second,pos=da.render_team_ranks(ev,1280,720)
            self.assertEqual(pos,at)
            self.assertEqual(first.size,second.size)
            y=team_rank_edges(1280,720)[2][1]-pos[1]
            self.assertIsNone(second.crop((0,y-20,second.width,y+20)).getbbox())
            self.assertEqual(first.crop((0,y+35,first.width,first.height)).tobytes(),
                             second.crop((0,y+35,second.width,second.height)).tobytes())
            self.assertIsNone(da.render_team_ranks({'draft':{'team':[]}},1280,720))

    def make_dock(self):
        dock=object.__new__(overlay.Shower)
        dock.visit=1
        dock.mode='draft'
        dock.dismissed_views={}
        dock.panel=Mock(view_kind='draft',target_hwnd=8,desired=True)
        dock.panel.mon=dict(left=0,top=0,width=1920,height=1080)
        dock.draft_event=event()
        dock.draft_panel=dock.draft_layout=dock.draft_slot_layout=None
        dock.draft_art=dock.draft_painted=None
        dock.refresh_draft_right=Mock()
        dock.content_scale=lambda *_:1.
        return dock

    def test_transparent_team_rows_do_not_restart_the_shared_panel(self):
        import win_overlay as win
        from panel_plan import VisibilityWatch
        dock = self.make_dock()
        p = dock.panel
        p.target_kind = 'client'
        p.over_game, p.disabled, p.last_check = True, False, 0
        p.pos, p.size, p.shown_at = (159,140), (241,425), 1
        p.watch = VisibilityWatch()
        with TemporaryDirectory() as tmp, patch.object(overlay, 'foreground', return_value=8), \
                patch.object(da, 'hero_stats', side_effect=stats), \
                patch.object(win.HEAVY_WORK, 'allow', return_value=True), \
                patch.object(win, '_visibility_sample') as sampled, \
                patch.object(win, 'bg_ratio', side_effect=[452/1536, 452/1536]):
            path = Path(tmp)/'settings.json'
            # The same HWND can go from explicit rows to narrow-screen fallback to rail.
            for on_rows, margin in ((True, 510), (False, 0), (False, 510)):
                path.write_text(json.dumps({'draft_team_on_rows':on_rows}), encoding='utf8')
                dock.settings = overlay.read_game_settings(path)
                dock.frame_target = (8,(margin,0,margin+1534,862),'client')
                dock.panel.mon = dict(left=0,top=0,width=2560,height=1440)
                dock.refresh_draft()
                win.Panel._check_visible(p, 10)
                win.Panel._check_visible(p, 11.1)
                if on_rows or not margin:
                    self.assertEqual(dock.draft_rail_slot, 'ranks')
                    self.assertFalse(p.disabled)
                    p._sct.grab.assert_not_called()
                    p.hide.assert_not_called()
                else:
                    self.assertEqual(dock.draft_rail_slot, 'left')
                    self.assertEqual(sampled.call_count, 2)
                    self.assertTrue(p.disabled)
                    p.hide.assert_called_once()

    def test_legacy_and_malformed_location_preferences_keep_auto_layout(self):
        with TemporaryDirectory() as tmp:
            path=Path(tmp)/'settings.json'
            self.assertFalse(overlay.read_game_settings(path).draft_team_on_rows)
            for value in ({}, {'draft_team_on_rows': 1}, {'draft_team_on_rows': 'true'},
                          {'draft_team_on_rows': False}, {'draft_team_on_rows': None}):
                path.write_text(json.dumps(value), encoding='utf-8-sig')
                self.assertEqual(overlay.read_game_settings(path), overlay.GamePreferences())

    def test_location_switch_updates_existing_draft_and_respects_master_toggle(self):
        dock=self.make_dock()
        p=dock.panel
        with TemporaryDirectory() as tmp, patch.object(overlay,'foreground',return_value=8), \
                patch.object(da,'hero_stats',side_effect=stats):
            path=Path(tmp)/'settings.json'
            def apply(rows,enabled=True,margin=420):
                path.write_text(json.dumps(dict(draft_team_enabled=enabled,
                                                draft_team_on_rows=rows)), encoding='utf-8-sig')
                dock.settings=overlay.read_game_settings(path)
                dock.frame_target=(8,(margin,0,margin+1280,720),'client')
                dock.refresh_draft()
                return dock.draft_rail_slot

            self.assertEqual(apply(False),'left')
            self.assertIn('dismiss',p.show_image.call_args.kwargs['hotspots'])
            p.take_actions.return_value=['dismiss']
            dock.consume_actions(p)
            self.assertEqual(dock.draft_rail_slot,'tab')
            self.assertEqual(apply(True),'ranks')
            self.assertEqual(p.show_image.call_args.kwargs['hotspots'],{})
            self.assertGreater(p.inline_anchor[0],0)
            paints=p.show_image.call_count
            self.assertEqual(apply(True),'ranks')
            self.assertEqual(p.show_image.call_count,paints)
            self.assertEqual(apply(False),'left')
            self.assertEqual(p.inline_anchor,(-360,0))
            self.assertEqual(apply(False,margin=359),'ranks')
            self.assertEqual(p.show_image.call_args.kwargs['hotspots'],{})
            self.assertEqual(apply(True,margin=359),'ranks')
            self.assertEqual(apply(True,enabled=False),'hidden')
            self.assertTrue(dock.settings.draft_team_on_rows)
            self.assertTrue(p.hide.called)
            self.assertEqual(apply(True),'ranks')
            self.assertEqual(p.show_image.call_args.kwargs['hotspots'],{})
            self.assertEqual(apply(False),'left')
            self.assertIn('dismiss',p.show_image.call_args.kwargs['hotspots'])

    def test_only_automatic_rows_notify_settings_even_when_client_is_in_background(self):
        import ctypes
        from ctypes import wintypes as wt
        import uuid
        dock=self.make_dock()
        signal=dock.draft_auto_rows=overlay.TeamRowsAuto()
        signal.name=r'Local\HaidouTeamRowsAuto_test_' + uuid.uuid4().hex
        self.addCleanup(signal.set,False)
        kernel=ctypes.WinDLL('kernel32',use_last_error=True)
        kernel.OpenEventW.argtypes=[wt.DWORD,wt.BOOL,wt.LPCWSTR]
        kernel.OpenEventW.restype=wt.HANDLE
        kernel.CloseHandle.argtypes=[wt.HANDLE]

        def notified():
            handle=kernel.OpenEventW(0x100000,False,signal.name)  # SYNCHRONIZE
            if handle:
                self.assertTrue(kernel.CloseHandle(handle))
            return bool(handle)

        with patch.object(overlay,'foreground',return_value=8) as front, \
                patch.object(da,'hero_stats',side_effect=stats):
            dock.frame_target=(8,(359,0,1639,720),'client')
            dock.refresh_draft()
            self.assertTrue(notified())
            initial=signal.handle
            front.return_value=42  # Settings took focus. Verified client still exists.
            dock.refresh_draft()
            self.assertEqual(signal.handle,initial)
            self.assertTrue(notified())
            dock.frame_target=(8,(360,0,1640,720),'client')
            dock.refresh_draft()
            self.assertFalse(notified())
            dock.frame_target=(8,(359,0,1639,720),'client')
            dock.refresh_draft()
            self.assertTrue(notified())
            dock.settings=overlay.GamePreferences(draft_team_on_rows=True)
            dock.refresh_draft()
            self.assertEqual(dock.draft_rail_slot,'ranks')
            self.assertFalse(notified())
            dock.settings=overlay.GamePreferences()
            dock.refresh_draft()
            self.assertTrue(notified())
            dock.settings=overlay.GamePreferences(draft_team_enabled=False)
            dock.refresh_draft()
            self.assertFalse(notified())
            dock.settings=overlay.GamePreferences()
            dock.refresh_draft()
            self.assertTrue(notified())
            dock.hide_draft()
            self.assertFalse(notified())

    def test_notification_access_denied_never_prevents_ranks_or_retries_per_frame(self):
        import win_overlay
        dock=self.make_dock()
        dock.draft_auto_rows=overlay.TeamRowsAuto()
        with patch.object(win_overlay,'_k32') as k, patch.object(overlay,'foreground',return_value=8), \
                patch.object(da,'hero_stats',side_effect=stats):
            k.CreateEventW.side_effect=PermissionError
            dock.frame_target=(8,(359,0,1639,720),'client')
            dock.refresh_draft()
            dock.refresh_draft()
            self.assertEqual(dock.draft_rail_slot,'ranks')
            self.assertEqual(dock.panel.show_image.call_args.kwargs['hotspots'],{})
            k.CreateEventW.assert_called_once_with(None,True,True,r'Local\HaidouTeamRowsAuto')
            dock.hide_draft()
            k.CloseHandle.assert_not_called()

    def test_resize_and_change_champion_never_put_buttons_on_team(self):
        dock=self.make_dock()
        p=dock.panel
        with patch.object(overlay,'foreground',return_value=8),patch.object(da,'hero_stats',side_effect=stats):
            dock.frame_target=(8,(320,0,1600,720),'client')
            dock.refresh_draft(force=True)
            self.assertEqual(p.show_image.call_args.kwargs['hotspots'],{})
            self.assertEqual(dock.draft_rail_slot,'ranks')
            original=p.show_image.call_args.args[0].tobytes()
            dock.refresh_draft()
            self.assertEqual(p.show_image.call_count,1)
            dock.draft_event['draft']['team'][0]['championId']=5
            dock.refresh_draft()
            self.assertNotEqual(p.show_image.call_args.args[0].tobytes(),original)
            dock.frame_target=(8,(360,0,1640,720),'client')
            dock.refresh_draft()
            self.assertEqual(p.inline_anchor,(-360,0))
            self.assertIn('dismiss',p.show_image.call_args.kwargs['hotspots'])
            p.take_actions.return_value=['dismiss']
            dock.consume_actions(p)
            self.assertEqual(dock.draft_rail_slot,'tab')
            self.assertEqual(p.inline_anchor,(-88,0))
            p.take_actions.return_value=['draft-team-open']
            dock.consume_actions(p)
            self.assertEqual(dock.draft_rail_slot,'left')
            dock.frame_target=(8,(359,0,1639,720),'client')
            dock.refresh_draft()
            self.assertEqual(p.show_image.call_args.kwargs['hotspots'],{})
            self.assertEqual(dock.draft_rail_slot,'ranks')
            self.assertFalse(dock.dismissed_views)
            dock.settings=overlay.GamePreferences(draft_team_enabled=False)
            dock.refresh_draft()
            self.assertEqual(dock.draft_rail_slot,'hidden')
            self.assertTrue(p.hide.called)
