#!/usr/bin/env python3
"""Reproduce the Stage108 source-only ZIP from Stage107 and a Stage108 source tree."""
import hashlib
from pathlib import Path, PurePosixPath
import sys
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

stage = 'SemBackDotNet10/migration/stages/Stage108-Authentication/'
updated = {
    'Stage67LocalRefresh/Program.cs',
    *('SemBackDotNet10/' + p for p in [
        'Controllers/AuthController.cs',
        'Program.cs',
        'SecurityDomain/Authentication/AuthenticationRequest.cs',
        'SecurityDomain/Infrastructure/Authentication/JdbcAuthenticationService.cs',
        'SecurityDomain/Infrastructure/Authentication/KeycloakAuthenticationExtensions.cs',
        'SecurityDomain/Infrastructure/Authentication/LdapAuthenticationProvider.cs',
        'SecurityDomain/Infrastructure/Authentication/LocalTokenService.cs',
        'SecurityDomain/Infrastructure/Authentication/ProviderAuthenticationService.cs',
        'SecurityDomain/Infrastructure/Security/LocalUserClaimsMiddleware.cs',
        'SecurityDomain/Model/dto/jwt/JwtRequest.cs',
    ]),
}
added = {
    'SemBackDotNet10/SecurityDomain/Infrastructure/Authentication/SemAuthenticationSettings.cs',
    *(stage + n for n in ('Program.cs', 'Projections.cs', 'SecurityChecks.csproj', 'Stage108.fa.md', 'Verification.json', 'pack-stage108.py')),
}

if len(sys.argv) != 4:
    raise SystemExit('Usage: pack-stage108.py STAGE107_ZIP STAGE108_TREE_ROOT OUTPUT_ZIP')
baseline, root, output = map(Path, sys.argv[1:])
if baseline.resolve() == output.resolve():
    raise SystemExit('Use a different output path.')

def validate_path(name):
    path = PurePosixPath(name)
    if path.is_absolute() or '..' in path.parts or '\\' in name or ':' in name or path.name.lower() == 'db.sql' or path.suffix.lower() in {'.nupkg', '.dll', '.exe', '.pdb'} or set(path.parts) & {'bin', 'obj', '.git'}:
        raise ValueError(f'Unexpected archive entry: {name}')

with ZipFile(baseline) as previous:
    files = [n for n in previous.namelist() if not n.endswith('/')]
    assert len(files) == len(set(files)) == 1746
    assert updated <= set(files) and added.isdisjoint(files)
    assert all((root / name).is_file() for name in updated | added)
    for name in set(files) | added:
        validate_path(name)
    with ZipFile(output, 'w', compression=ZIP_DEFLATED, compresslevel=9) as archive:
        for name in sorted(set(files) | added):
            if name in updated or name in added:
                data = (root / name).read_bytes()
            else:
                data = previous.read(name)
            info = ZipInfo(name, (2026, 11, 28, 0, 0, 0))
            info.create_system = 3
            info.external_attr = (0o100755 if name.endswith('.sh') else 0o100644) << 16
            archive.writestr(info, data, compress_type=ZIP_DEFLATED, compresslevel=9)
with ZipFile(output) as archive:
    assert archive.testzip() is None
    assert set(archive.namelist()) == set(files) | added
with output.open('rb') as archive:
    digest = hashlib.file_digest(archive, 'sha256').hexdigest()
output.with_name(output.name + '.sha256').write_text(f'{digest}  {output.name}\n', encoding='ascii')
print(f'{len(files)} baseline files, {len(added)} additions, {len(updated)} overlays; archive verified.')
