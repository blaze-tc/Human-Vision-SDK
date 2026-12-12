import hashlib
import json
import unittest

from package_release_snapshot import unity_runtime_payload


class RuntimePayloadTests(unittest.TestCase):
    def test_only_package_storage_changes(self):
        model = b'graph'
        digest = hashlib.sha256(model).hexdigest()
        hashes = {'RuntimeData/body.onnx': digest, 'Runtime/plugin.dll': 'kept'}
        files = {'package/RuntimeData/body.onnx': model,
                 'package/RuntimeData/body.onnx.meta': b'meta',
                 'package/RuntimeData.meta': b'folder',
                 'package/Runtime/plugin.dll': b'plugin',
                 'package/asset-sha256.json': json.dumps(hashes).encode()}
        result = unity_runtime_payload(files)
        self.assertNotIn('package/RuntimeData/body.onnx', result)
        self.assertNotIn('package/RuntimeData.meta', result)
        self.assertEqual(result['package/RuntimeData~/body.onnx'], model)
        self.assertEqual(result['package/RuntimeData~/body.onnx.meta'], b'meta')
        self.assertEqual(result['package/Runtime/plugin.dll'], b'plugin')
        self.assertEqual(json.loads(result['package/asset-sha256.json']),
                         {'RuntimeData~/body.onnx': digest, 'Runtime/plugin.dll': 'kept'})
        self.assertEqual(files['package/RuntimeData/body.onnx'], model)
        self.assertEqual(unity_runtime_payload(result), result)

    def test_hidden_and_absent_folder_meta_are_not_imported(self):
        folder = b'fileFormatVersion: 2\nfolderAsset: yes\n'
        files = {'package/Documentation~.meta': folder,
                 'package/Documentation~/guide.md': b'guide',
                 'package/Samples~.meta': folder,
                 'package/Samples~/Demo/main.unity.meta': b'scene',
                 'package/Models.meta': folder,
                 'package/Runtime.meta': folder,
                 'package/Runtime/component.cs': b'script'}
        result = unity_runtime_payload(files)
        self.assertEqual(set(files) - set(result), {
            'package/Documentation~.meta', 'package/Samples~.meta', 'package/Models.meta'})

    def test_reject_two_roots_and_leave_input_alone(self):
        with self.assertRaises(ValueError):
            unity_runtime_payload({'package/RuntimeData/a': b'one',
                                   'package/RuntimeData~/b': b'two'})
        data = {'package/Runtime/input.cs': b'code'}
        self.assertEqual(unity_runtime_payload(data), data)


if __name__ == '__main__':
    unittest.main()
