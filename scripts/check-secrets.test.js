// node scripts/check-secrets.test.js
// .cache/ に使い捨てのリポジトリを作り、本物の git commit で検査を通す。
// 禁止される例は、このファイル自体が検査に掛からないよう文字列を分割して書く。
'use strict';

const { spawnSync } = require('node:child_process');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const root = path.resolve(__dirname, '..');
const base = path.join(root, '.cache', 'hook-test');
fs.mkdirSync(base, { recursive: true });
const run = fs.mkdtempSync(path.join(base, 'run-'));
const hooks = path.join(__dirname, 'hooks');
const NOREPLY = '1+tester@' + 'users.noreply.github.com';

let count = 0;
let failed = 0;
function attempt(label, expectOk, { name = 'a.md', body = 'ok\n', message = 'test', email = NOREPLY, local, allowed } = {}) {
  const repo = path.join(run, String(++count));
  fs.mkdirSync(path.dirname(path.join(repo, name)), { recursive: true });
  const git = (...a) => spawnSync('git', a, {
    cwd: repo,
    encoding: 'utf8',
    env: {
      ...process.env,
      GIT_AUTHOR_NAME: 'tester', GIT_AUTHOR_EMAIL: email,
      GIT_COMMITTER_NAME: 'tester', GIT_COMMITTER_EMAIL: NOREPLY,
    },
  });
  git('init', '-q');
  git('config', 'core.hooksPath', hooks);
  if (local) {
    fs.mkdirSync(path.join(repo, '.secrets'));
    fs.writeFileSync(path.join(repo, '.secrets', 'forbidden.txt'), local);
  }
  if (allowed) {
    fs.mkdirSync(path.join(repo, 'scripts'));
    fs.writeFileSync(path.join(repo, 'scripts', 'allowed-binaries.txt'), allowed);
  }
  fs.writeFileSync(path.join(repo, name), body);
  fs.writeFileSync(path.join(repo, 'message.txt'), message);
  if (git('add', '--', name).status !== 0) throw new Error(`git add: ${label}`);
  const r = git('commit', '-q', '-F', 'message.txt');
  // 失敗の理由が検査であることまで見る
  const ok = expectOk ? r.status === 0 : r.status !== 0 && r.stderr.includes('commit 停止:');
  if (!ok) failed++;
  console.log(`${ok ? 'PASS' : 'FAIL'}  ${label}`);
}

attempt('普通の日本語文書', true, { body: '円形アプリ切り替え\n' });
attempt('noreply のメール', true, { body: NOREPLY });
attempt('共有フォルダのパス', true, { body: 'C:' + '\\Users\\Public\\x' });
attempt('置き換え表記のパス', true, { body: 'C:' + '\\Users\\<user>\\x' });
attempt('アセンブリの公開トークン', true, { body: 'publicKeyToken=' + '"6595b64144ccf1df"' });
attempt('ユーザー名', false, { body: `日本語 ${os.userInfo().username.toUpperCase()}` });
attempt('PC名', false, { body: os.hostname().toLowerCase() });
attempt('ユーザー名入りパス', false, { body: 'D:' + '\\Users\\someone\\x' });
attempt('スラッシュ表記のパス', false, { body: '/c/' + 'Users/someone/x' });
attempt('個人メール', false, { body: 'person@' + 'example.org' });
attempt('秘密鍵', false, { body: '-----BEGIN ' + 'PRIVATE KEY-----' });
attempt('トークン', false, { body: 'ghp' + '_' + 'a'.repeat(36) });
attempt('秘密値の代入', false, { body: 'api' + 'Key = "' + 'a'.repeat(24) + '"' });
attempt('登録した禁止語（日本語・大小文字）', false, { body: '前 ダミー語Abc 後', local: 'ダミー語abc\n' });
attempt('バイナリ', false, { name: 'icon.ico', body: Buffer.from([0, 1, 2]) });
const icon = Buffer.from([0, 1, 2]);
const iconHash = require('node:crypto').createHash('sha256').update(icon).digest('hex');
attempt('許可したバイナリ', true, { name: 'icon.ico', body: icon, allowed: `# 許可\n${iconHash.toUpperCase()}  icon.ico\n` });
attempt('許可と中身が違うバイナリ', false, { name: 'icon.ico', body: Buffer.from([0, 1, 3]), allowed: `${iconHash} icon.ico\n` });
attempt('許可と場所が違うバイナリ', false, { name: 'other.ico', body: icon, allowed: `${iconHash} icon.ico\n` });
attempt('設計資料（他社アイコン）', false, { name: 'docs/design/local/x.md' });
attempt('コミット文の個人メール', false, { message: 'person@' + 'example.org' });
attempt('author が noreply でない', false, { email: 'person@' + 'example.org' });

console.log(`${count - failed}/${count} passed`);
process.exitCode = failed ? 1 : 0;
