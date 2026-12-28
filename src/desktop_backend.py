"""Private desktop actions. This module never launches the assistant itself.

Only the visible controller owns helper lifetime. An OCR install finishing after
the user closes the window must not unexpectedly start background workers.
"""
import argparse
import json
from pathlib import Path


def check_environment(check=None):
    current = 'E10'
    def stage(value):
        nonlocal current
        current = value
    try:
        if check is None:
            from portable_boot import self_check
            result = self_check(stage)
        else:
            result = check()
        if type(result.get('ready')) is not bool:
            return {'ready': False, 'state': 'error', 'error': 'E09'}
        if result['ready']:
            return {'ready': True, 'state': 'ready'}
        if result.get('ocr') == 'missing':
            return {'ready': False, 'state': 'missing'}
        return {'ready': False, 'state': 'error', 'error': 'E13'}
    except Exception as error:
        native = getattr(error, 'winerror', None)
        code = {225:'E05', 226:'E05', 5:'E02', 39:'E06', 112:'E06'}.get(native, current)
        return {'ready': False, 'state': 'error', 'error': code}


def install_environment(owner=None, probe=None, install=None, check=None):
    import ocr_setup
    probe = probe or ocr_setup.probe_ocr
    install = install or ocr_setup.install_windows_ocr
    before = probe()
    if before.ready:
        return check_environment(check)
    # Failed detection is not evidence that a component is absent.
    if before.state != 'missing':
        return {'ready': False, 'state': 'error', 'error': 'E13'}
    code = install(owner)
    after = probe()
    state = ocr_setup.installation_result(code, after)
    if state == 'ready':
        return check_environment(check)
    return {'ready': False, 'state': state, 'code': code}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--install', action='store_true')
    parser.add_argument('--owner', type=int)
    parser.add_argument('--report', type=Path, required=True)
    args = parser.parse_args()
    try:
        result = install_environment(args.owner) if args.install else check_environment()
    except Exception:
        result = {'ready': False, 'state': 'error', 'error': 'E09'}
    # The desktop does not consume detailed self-check data. Bound the private
    # reply even if a future probe returns a library path, raw text or sys.path.
    report = {'ready': result.get('ready') is True, 'state': result['state']}
    if report['state'] == 'error':
        known = ('E02', 'E05', 'E06', 'E10', 'E11', 'E12', 'E13')
        report['error'] = result.get('error') if result.get('error') in known else 'E09'
    args.report.parent.mkdir(parents=True, exist_ok=True)
    temp = args.report.with_suffix('.tmp')
    try:
        temp.write_text(json.dumps(report, ensure_ascii=False), encoding='utf-8')
        temp.replace(args.report)
    finally:
        try:
            temp.unlink(missing_ok=True)
        except OSError:
            pass
    return 0 if report['ready'] else 2


if __name__ == '__main__':
    raise SystemExit(main())
