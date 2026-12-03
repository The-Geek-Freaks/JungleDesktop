import importlib.util
import pathlib
import unittest
from unittest import mock

spec = importlib.util.spec_from_file_location('helper', pathlib.Path(__file__).with_name('jungledesktop-x11.py'))
helper = importlib.util.module_from_spec(spec)
spec.loader.exec_module(helper)

class ParserTests(unittest.TestCase):
    def test_query(self):
        n, outputs = helper.parse_query('Screen 0: minimum 8 x 8, current 1920 x 1080, maximum 8192 x 8192\nHDMI-1 connected primary 1920x1080+0+0\n')
        self.assertEqual(n, (8, 8, 1920, 1080, 8192, 8192))
        self.assertIn('HDMI-1 connected', outputs)

    def test_monitors(self):
        parsed = helper.parse_monitors('Monitors: 2\n 0: +*HDMI-1 1920/500x1080/280+0+0  HDMI-1\n 1: JungleDesktop_abc 1920/508x462/122+1920+0\n')
        self.assertEqual(parsed['JungleDesktop_abc'], (1920, 508, 462, 122, 1920, 0))
        self.assertEqual(len(parsed), 2)

    def test_invalid_monitor_count(self):
        with self.assertRaises(RuntimeError):
            helper.parse_monitors('Monitors: 1\n')

    def test_no_display_fails_closed(self):
        with mock.patch.object(helper.sys, 'argv', ['helper', '--create']), mock.patch.dict(helper.os.environ, {}, clear=True):
            self.assertEqual(helper.main(), 1)

    def test_create_and_restore(self):
        state = {'width': 1920, 'monitor': None, 'calls': []}
        handlers = {}
        def fake_run(*args):
            state['calls'].append(args)
            if args == ('--query',):
                return 'Screen 0: minimum 8 x 8, current %d x 1080, maximum 8192 x 8192\nHDMI-1 connected primary 1920x1080+0+0\n' % state['width']
            if args == ('--listmonitors',):
                own = state['monitor']
                return 'Monitors: %d\n 0: +*HDMI-1 1920/500x1080/280+0+0 HDMI-1\n' % (2 if own else 1) + (' 1: %s 1920/508x462/122+1920+0 %s\n' % (own, own) if own else '')
            if args[0] == '--fb':
                state['width'] = int(args[1].split('x')[0])
            elif args[0] == '--setmonitor':
                state['monitor'] = args[1]
            elif args[0] == '--delmonitor':
                self.assertEqual(args[1], state['monitor'])
                state['monitor'] = None
            return ''
        def install(sig, handler): handlers[sig] = handler
        def stop(_): handlers[helper.signal.SIGTERM](helper.signal.SIGTERM, None)
        with mock.patch.object(helper.sys, 'argv', ['helper', '--create']), mock.patch.dict(helper.os.environ, {'DISPLAY': ':99'}, clear=True), mock.patch.object(helper, 'run', side_effect=fake_run), mock.patch.object(helper, 'root_capture') as capture, mock.patch.object(helper.signal, 'signal', side_effect=install), mock.patch.object(helper.time, 'sleep', side_effect=stop):
            self.assertEqual(helper.main(), 0)
        capture.assert_called_once_with(1920, 0, 1920, 462)
        self.assertEqual(state['width'], 1920)
        self.assertIsNone(state['monitor'])

    def test_cleanup_problems_are_nonzero(self):
        for problem in ('changed_topology', 'xrandr_failure'):
            with self.subTest(problem=problem):
                state = {'width': 1920, 'monitor': None, 'stopping': False, 'restored': False}
                handlers = {}
                def fake_run(*args):
                    if args == ('--query',):
                        output = 'HDMI-1 connected primary 1920x1080+0+0'
                        if state['stopping'] and problem == 'changed_topology':
                            output += ' changed'
                        return 'Screen 0: minimum 8 x 8, current %d x 1080, maximum 8192 x 8192\n%s\n' % (state['width'], output)
                    if args == ('--listmonitors',):
                        if state['stopping'] and problem == 'xrandr_failure':
                            raise RuntimeError('injected xrandr failure')
                        own = state['monitor']
                        return 'Monitors: %d\n 0: +*HDMI-1 1920/500x1080/280+0+0 HDMI-1\n' % (2 if own else 1) + (' 1: %s 1920/508x462/122+1920+0\n' % own if own else '')
                    if args[0] == '--fb':
                        state['width'] = int(args[1].split('x')[0])
                        state['restored'] = state['stopping']
                    elif args[0] == '--setmonitor': state['monitor'] = args[1]
                    elif args[0] == '--delmonitor': state['monitor'] = None
                    return ''
                def install(sig, handler): handlers[sig] = handler
                def stop(_):
                    state['stopping'] = True
                    handlers[helper.signal.SIGTERM](helper.signal.SIGTERM, None)
                with mock.patch.object(helper.sys, 'argv', ['helper', '--create']), mock.patch.dict(helper.os.environ, {'DISPLAY': ':99'}, clear=True), mock.patch.object(helper, 'run', side_effect=fake_run), mock.patch.object(helper, 'root_capture'), mock.patch.object(helper.signal, 'signal', side_effect=install), mock.patch.object(helper.time, 'sleep', side_effect=stop):
                    self.assertEqual(helper.main(), 1)
                self.assertFalse(state['restored'])

if __name__ == '__main__':
    unittest.main()



