"""Check the actual Entropy Zero release IPA before uploading it to Apple."""
import plistlib
import sys
from pathlib import PurePosixPath
from zipfile import ZipFile


def check(archive):
    with ZipFile(archive) as ipa:
        files = set(ipa.namelist())
        info, = [f for f in files if f.startswith('Payload/') and f.endswith('.app/Info.plist') and f.count('/') == 2]
        root = info[:-len('Info.plist')]
        settings = plistlib.loads(ipa.read(info))
        google = plistlib.loads(ipa.read(root + 'GoogleService-Info.plist'))
        schemes = [s for group in settings['CFBundleURLTypes'] for s in group['CFBundleURLSchemes']]
        if (settings['CFBundleIdentifier'] != google['BUNDLE_ID']
                or settings['GIDClientID'] != google['CLIENT_ID']
                or google['REVERSED_CLIENT_ID'] not in schemes):
            raise SystemExit('Firebase app or Google sign-in callback mismatch')
        manifests = {f for f in files if f.startswith(root) and f.endswith('/PrivacyInfo.xcprivacy')}
        required = {root + 'Frameworks/UnityFramework.framework/PrivacyInfo.xcprivacy'}
        for product in ('Firebase_FirebaseAuth', 'Firebase_FirebaseCore', 'Firebase_FirebaseFirestore',
                        'GoogleSignIn_GoogleSignIn', 'AppAuth_AppAuth', 'GTMAppAuth_GTMAppAuth',
                        'GoogleUtilities_GoogleUtilities-UserDefaults', 'GTMSessionFetcher_GTMSessionFetcherCore'):
            required.add(root + product + '.bundle/PrivacyInfo.xcprivacy')
        if required - manifests:
            raise SystemExit('Missing privacy manifests: ' + ', '.join(sorted(required - manifests)))
        for path in sorted(manifests):
            manifest = plistlib.loads(ipa.read(path))
            if (manifest.get('NSPrivacyTracking') or manifest.get('NSPrivacyTrackingDomains')
                    or any(d.get('NSPrivacyCollectedDataTypeTracking')
                           for d in manifest.get('NSPrivacyCollectedDataTypes', []))):
                raise SystemExit('Review tracking disclosure for ' + PurePosixPath(path).parent.name)
        print(settings['CFBundleShortVersionString'], settings['CFBundleVersion'],
              len(manifests), 'manifests, no declared tracking, Google callback matches')


if __name__ == '__main__':
    check(sys.argv[1])
