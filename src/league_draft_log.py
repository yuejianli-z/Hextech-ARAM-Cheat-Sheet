"""Read the active client's own draft events if gameflow is unavailable.

Only the phase, queue evidence and anonymous draft fields survive a read.
Never mirror the log, use a previous process, or infer a local player.
"""
import json
import os
from pathlib import Path
import re
import time


def _client_path(pid):
    import ctypes
    from ctypes import wintypes
    kernel = ctypes.WinDLL('kernel32')
    kernel.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
    kernel.OpenProcess.restype = wintypes.HANDLE
    kernel.QueryFullProcessImageNameW.argtypes = [wintypes.HANDLE, wintypes.DWORD, wintypes.LPWSTR,
                                                   ctypes.POINTER(wintypes.DWORD)]
    kernel.CloseHandle.argtypes = [wintypes.HANDLE]
    handle = kernel.OpenProcess(0x1000, False, pid)
    if not handle:
        return None
    try:
        buf = ctypes.create_unicode_buffer(32768)
        n = wintypes.DWORD(len(buf))
        if kernel.QueryFullProcessImageNameW(handle, 0, buf, ctypes.byref(n)):
            return Path(buf.value)
    finally:
        kernel.CloseHandle(handle)


def locate(pid, ux):
    roots = []
    for process in (pid, ux):
        exe = _client_path(process)
        if exe and exe.name.lower() in ('leagueclient.exe', 'leagueclientux.exe'):
            roots += [exe.parent, exe.parent/'Game', exe.parent.parent/'Game']
    if os.environ.get('LOL_GAME_CFG'):
        roots.append(Path(os.environ['LOL_GAME_CFG']).parent.parent)
    if not roots:
        from game_cfg import CANDIDATES
        roots.extend(Path(cfg).parent.parent for cfg in CANDIDATES)
    newest, modified = None, 0
    for root in dict.fromkeys(roots):
        try:
            for file in (root/'Logs'/'LeagueClient Logs').glob(f'*_{pid}_LeagueClient.log'):
                stamp = file.stat().st_mtime
                if stamp > modified:
                    newest, modified = file, stamp
        except OSError:
            continue
    return newest


_PHASE = re.compile(rb"rcp-be-lol-gameflow\| GameflowStateMachine LogStateEntry:\w+ 'Gameflow::([^']+)'")
_QUEUE = b'rcp-be-lol-gameflow| UpdateQueueData: '
_CREATE = b'rcp-be-lol-champ-select| Creating champ select session.'
_SESSION = b'rcp-be-lol-champ-select| /lol-champ-select/v1/session: '
_DELETE = b'rcp-be-lol-champ-select| Deleting champ select session.'
_TAIL = 512 * 1024
_PREVIEW_SECONDS = 6.
# Observed top-level session.queueId for matchmade and custom KIWI.
# Neither mapId nor the nested gameTypeConfig.id identifies this mode.
KIWI_QUEUE_IDS = frozenset((2400, 3270))
_PREDECESSORS = {
    'Matchmaking': ('Lobby', 'ReadyCheck'),  # a failed ready check can requeue
    'ReadyCheck': ('Lobby', 'Matchmaking'),
    'ChampSelect': ('Lobby', 'Matchmaking', 'ReadyCheck'),
}


def _excluded(record):
    # Only explicit facts about the active session. The client also advertises
    # spectatorEnabled and isBotHonoringAllowed in normal KIWI matchmaking.
    return (record.get('gameMode') not in (None, 'KIWI') or
            any(record.get(k) for k in ('isSpectating', 'isSpectator', 'isCoopVsAI', 'isTutorial')))


class DraftLog:
    def __init__(self, parse):
        self.parse = parse
        self.reset()

    def reset(self):
        self.path = self.owner = None
        self.offset = self.next_search = 0
        self._clear_phase()

    def _clear_phase(self):
        self.phase = self.draft = None
        self.kiwi_queue = self.creating = False
        self.awaiting_create_until = None
        self._clear_mode()

    def _clear_mode(self):
        self._queue_id = self._custom = None
        self._queue_kiwi = self._session_kiwi = self._denied = False

    @property
    def kiwi_rejected(self):
        return self.phase == 'ChampSelect' and self._denied

    @property
    def kiwi_confirmed(self):
        return (self.phase == 'ChampSelect' and not self._denied
                and (self._queue_kiwi or self._session_kiwi))

    def _queue_update(self, queue):
        # Preserve a veto through ready checks and retries in this queue.
        # A new lobby, a new client, or leaving selection resets all evidence.
        qid, custom = queue.get('id'), queue.get('isCustom')
        if (_excluded(queue)
                or (qid is not None and type(qid) is not int)
                or (custom is not None and type(custom) is not bool)
                or (qid in KIWI_QUEUE_IDS and custom is not None and custom is not (qid == 3270))):
            self._denied = True
        self._queue_kiwi = queue.get('gameMode') == 'KIWI'
        self._queue_id = qid if type(qid) is int else None
        self._custom = custom if type(custom) is bool else None

    def _check_session_mode(self, session):
        qid, custom = session.get('queueId'), session.get('isCustomGame')
        known = type(qid) is int and qid in KIWI_QUEUE_IDS
        # Do not inherit a different lobby's mode. A new queue number can still
        # work when a matching queue event explicitly identifies it as KIWI.
        if _excluded(session):
            self._denied = True
        if qid is not None and (type(qid) is not int or
                (self._queue_id is not None and self._queue_id != qid) or
                (not known and qid != self._queue_id)):
            self._denied = True
        if custom is not None and ((known and custom is not (qid == 3270))
                or (self._custom is not None and custom is not self._custom)):
            self._denied = True
        return known

    def _preview(self, until):
        self.draft = dict(initialSelectionPending=True, readInitialTitles=True,
                          initialPreview=True, initialPreviewUntil=until)
        self.awaiting_create_until = None

    def _consume(self, line, live_at=None):
        # Only accept the native module/severity prefix, never quoted text
        # embedded in a message, chat, or another log component.
        prefix = line.split(b'|', 2)
        if (len(prefix) != 3 or prefix[1].strip() not in (b'ALWAYS', b'OKAY')
                or not prefix[0].replace(b'.', b'', 1).isdigit()):
            return
        body = prefix[2].lstrip()
        match = _PHASE.match(body)
        if match:
            previous = self.phase
            self.phase = match[1].split(b'::')[-1].decode('ascii', 'ignore')
            if previous not in _PREDECESSORS.get(self.phase, ()):
                self._clear_mode()
            self.draft = None
            # Start looking for visible cards only in the same live KIWI queue.
            # Create and ChampSelect can arrive in either order. No assigned
            # champion or team is inferred before the actual session.
            self.awaiting_create_until = None
            if (self.phase == 'ChampSelect' and previous == 'ReadyCheck'
                    and self.kiwi_queue and live_at is not None):
                self.awaiting_create_until = live_at + _PREVIEW_SECONDS
                if self.creating:
                    self._preview(self.awaiting_create_until)
            self.creating = False
            if not (live_at is not None and (previous, self.phase) in (
                    ('Matchmaking', 'ReadyCheck'), ('ReadyCheck', 'Matchmaking'))):
                self.kiwi_queue = False
        elif body.startswith(_QUEUE):
            can_confirm = self.phase == 'Matchmaking' or (self.phase == 'ReadyCheck' and self.kiwi_queue)
            self.kiwi_queue = self.creating = False
            self.awaiting_create_until = None
            if self.draft and self.draft.get('initialPreview'):
                self.draft = None
            if self.phase in ('Lobby', 'Matchmaking', 'ReadyCheck', 'ChampSelect'):
                try:
                    queue = json.loads(body[len(_QUEUE):])
                except (ValueError, RecursionError):
                    queue = None
                self._queue_update(queue if isinstance(queue, dict) else {})
                self.kiwi_queue = (can_confirm and live_at is not None and self._queue_kiwi
                                   and not self._denied and self._custom is False)
        elif body == _CREATE:
            self.creating = self.phase == 'ReadyCheck' and self.kiwi_queue and live_at is not None
            if (self.phase == 'ChampSelect' and self.awaiting_create_until is not None
                    and live_at is not None and live_at < self.awaiting_create_until):
                self._preview(self.awaiting_create_until)
        elif body.startswith(_DELETE):
            self._clear_mode()
            if self.phase == 'ChampSelect':
                self.phase = None
            self.draft = None
            self.kiwi_queue = self.creating = False
            self.awaiting_create_until = None
        elif self.phase == 'ChampSelect' and body.startswith(_SESSION):
            self.draft = None
            self._session_kiwi = False
            self.awaiting_create_until = None
            try:
                session = json.loads(body[len(_SESSION):])
                known_kiwi = self._check_session_mode(session)
                if (session.get('isSpectating') or not session.get('allowSubsetChampionPicks')
                        or not session.get('benchEnabled') or not 1 <= len(session['myTeam']) <= 5):
                    return
                data = self.parse(session)
                cells = [m['cellId'] for m in data['team']]
                if (not all(type(v) is int and v >= 0 for v in cells) or len(set(cells)) != len(cells)
                        or sum(m['isSelf'] for m in data['team']) != 1):
                    return
                if data.get('initialSelectionPending'):
                    data['readInitialTitles'] = True
                self._session_kiwi = known_kiwi
                self.draft = data
            except (ValueError, AttributeError, TypeError, KeyError, RecursionError, OverflowError):
                pass

    def read(self, path, now):
        info = path.stat()
        if not -2 <= now - info.st_mtime <= 90:
            self.offset = 0
            self._clear_phase()
            return
        if self.draft and self.draft.get('initialPreview') and now >= self.draft['initialPreviewUntil']:
            self.draft = None
        if info.st_size == self.offset:
            return
        # Never replay an early preview from a startup tail or a replaced log.
        live_at = now if self.offset and abs(now - info.st_mtime) <= 2 else None
        if info.st_size < self.offset or info.st_size-self.offset > _TAIL:
            self._clear_phase()
            live_at = None
            self.offset = max(0, info.st_size-_TAIL)
        with path.open('rb') as file:
            file.seek(self.offset)
            block = file.read(_TAIL)
        # A log append may end halfway through a UTF-8 character or JSON value.
        complete = block.rfind(b'\n')+1
        for line in block[:complete].splitlines():
            self._consume(line, live_at)
        self.offset += complete

    def poll(self, clients, ux, now=None):
        now = time.time() if now is None else now
        if not clients or len(clients) != 1 or not ux or len(ux) != 1:
            self.reset()
            return
        owner = clients[0], ux[0]
        if self.owner != owner:
            self.reset()
            self.owner = owner
        try:
            if self.path is None and now >= self.next_search:
                self.next_search = now + 3
                self.path = locate(*owner)
            if self.path:
                self.read(self.path, now)
        except (OSError, ValueError, AttributeError):
            self.reset()
            self.next_search = now+3
