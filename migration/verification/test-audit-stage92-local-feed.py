import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from zipfile import ZipFile

SCRIPT = Path(__file__).resolve().with_name('audit-stage92-local-feed.py')


class FeedTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        root = Path(temp.name)
        self.project = root / 'app.csproj'
        self.project.write_text('<Project><ItemGroup><PackageReference Include="Example.Core" '
                                'Version="1.2.3" /></ItemGroup></Project>')
        self.feed = root / 'feed'
        self.feed.mkdir()

    def package(self, name, version='1.2.3', data='one'):
        path = self.feed / name
        with ZipFile(path, 'w') as z:
            z.writestr('sample.nuspec', '<package xmlns="urn:example"><metadata><id>example.core</id>'
                       f'<version>{version}</version></metadata></package>')
            z.writestr('lib/placeholder.txt', data)
        return path

    def result(self, code):
        process = subprocess.run([sys.executable, str(SCRIPT), str(self.project), str(self.feed)],
                                 capture_output=True, text=True, timeout=10)
        self.assertEqual(process.returncode, code, process.stderr)
        return json.loads(process.stdout) if code != 2 else None

    def test_uses_manifest_not_filename(self):
        self.package('other.nupkg')
        row = self.result(0)['packages'][0]
        self.assertEqual(row['state'], 'present')
        self.assertRegex(row['archives'][0]['sha256'], r'^[0-9a-f]{64}$')

    def test_other_version_is_not_exact(self):
        self.package('Example.Core.1.2.3.nupkg', version='1.2.4')
        self.assertEqual(self.result(1)['packages'][0]['state'], 'missing')

    def test_invalid_archive(self):
        self.package('valid.nupkg')
        (self.feed / 'broken.nupkg').write_text('not a ZIP')
        self.assertEqual(self.result(1)['invalid_archives'], ['broken.nupkg'])

    def test_identical_duplicate(self):
        original = self.package('original.nupkg')
        (self.feed / 'copy.nupkg').write_bytes(original.read_bytes())
        self.assertEqual(self.result(0)['packages'][0]['state'], 'duplicate-identical')

    def test_conflicting_duplicate(self):
        self.package('first.nupkg')
        self.package('second.nupkg', data='two')
        self.assertEqual(self.result(1)['packages'][0]['state'], 'duplicate-conflict')

    def test_reject_version_expression(self):
        self.project.write_text('<Project><PackageReference Include="X" Version="$(V)" /></Project>')
        self.result(2)


if __name__ == '__main__':
    unittest.main(verbosity=2)
