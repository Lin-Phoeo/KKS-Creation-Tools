import json
from pathlib import Path
import tempfile
import unittest
from adapter import EditorControl, ControlError


class OfflineControl(EditorControl):
    calls = 0
    fail = False

    def call(self, *args, **kwargs):
        self.calls += 1
        if self.fail:
            raise TimeoutError('reply lost')
        return {'ok': True, 'state': {'revision': 4}}


class BoundaryTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.control = OfflineControl(self.temp.name)

    def tearDown(self):
        self.temp.cleanup()

    def test_exact_origin_and_path(self):
        self.assertTrue(self.control.allowed('https://kks-arcane.top/zzz-ui/editor/?v=5'))
        for value in ('https://kks-arcane.top.evil.test/zzz-ui/editor/',
                      'https://kks-arcane.top/zzz-ui/editor/other',
                      'https://user:pass@kks-arcane.top/zzz-ui/editor/', 'file:///tmp/editor.html'):
            self.assertFalse(self.control.allowed(value))

    def test_duplicate_write_not_repeated(self):
        first = self.control.mutate('s', 'same', 'undo', {}, 3)
        second = self.control.mutate('s', 'same', 'undo', {}, 3)
        self.assertFalse(first['replayed'])
        self.assertTrue(second['replayed'])
        self.assertEqual(self.control.calls, 1)

    def test_reused_id_with_different_body_rejected(self):
        self.control.mutate('s', 'same', 'undo', {}, 3)
        with self.assertRaises(ControlError):
            self.control.mutate('s', 'same', 'redo', {}, 4)
        self.assertEqual(self.control.calls, 1)

    def test_timeout_keeps_uncertain_receipt(self):
        self.control.fail = True
        with self.assertRaises(TimeoutError):
            self.control.mutate('s', 'timeout', 'undo', {}, 3)
        self.assertEqual(self.control.receipt('timeout')['status'], 'uncertain')
        with self.assertRaises(ControlError):
            self.control.mutate('s', 'timeout', 'undo', {}, 3)
        self.assertEqual(self.control.calls, 1)
        self.assertFalse((Path(self.temp.name) / 'write.lock').exists())

    def test_request_path_traversal_rejected(self):
        for request in ('../escape', '', None, 'a/b'):
            with self.assertRaises(ControlError):
                self.control.mutate('s', request, 'undo', {}, 3)
        self.assertEqual(self.control.calls, 0)

    def test_strict_revision(self):
        for revision in (None, True, 1.0, -1, '1'):
            with self.assertRaises(ControlError):
                self.control.mutate('s', 'strict', 'undo', {}, revision)
        self.assertEqual(self.control.calls, 0)

    def test_invalid_scopes_rejected(self):
        for value in (['admin'], 'dialogue', [None]):
            with self.assertRaises(ControlError):
                self.control.configure('s', 'scopes', value, 0, 'bad-scope')

    def test_nonfinite_or_boolean_time_rejected(self):
        for value in (float('nan'), float('inf'), -1, True, None, '1'):
            with self.assertRaises(ControlError):
                self.control.configure('s', 'seek', value, 0, 'bad-time')

    def test_lock_excludes_other_writer(self):
        with self.control.lock():
            with self.assertRaises(ControlError):
                self.control.mutate('s', 'locked', 'undo', {}, 0)
        self.assertEqual(self.control.calls, 0)

    def test_user_tab_cannot_be_closed(self):
        session = Path(self.temp.name) / 'sessions' / 'user.json'
        session.write_text(json.dumps({'owned_tab': False}), encoding='utf-8')
        with self.assertRaises(ControlError):
            self.control.close('user')

    def test_active_draft_cannot_be_closed(self):
        self.control.session = lambda value: {'owned_tab': True}
        self.control.state = lambda value: {'previewingDraft': True, 'unsaved': False}
        with self.assertRaisesRegex(ControlError, 'active draft'):
            self.control.close('draft')


if __name__ == '__main__':
    unittest.main()
