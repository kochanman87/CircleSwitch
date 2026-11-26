// コミット前の個人情報・秘密値・同梱禁止物の検査。
// このファイルも公開される前提。禁止する実値は書かない:
//   - Windows のユーザー名と PC 名は実行時に取得する
//   - その他の実値は git 管理外の .secrets/forbidden.txt に1行1語で置く（任意）
// 検査自体が失敗したら必ずコミットを止める。検出しても値は表示しない。
// grep を使わない理由: この開発機の Git Bash では grep -iF が異常終了し、検出なし扱いになった（2026-11-22）。
'use strict';

const { execFileSync } = require('node:child_process');
const crypto = require('node:crypto');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const git = (...args) => execFileSync('git', args, { maxBuffer: 64 * 1024 * 1024, stdio: ['ignore', 'pipe', 'inherit'] });

const ALLOWED_EMAIL = /@users\.noreply\.github\.com$|^noreply@anthropic\.com$/i;
const EMAIL = /[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}/g;
const USER_PATH = /(?:\b[a-z]:|\/[a-z])[\\/]+users[\\/]+(?!public\b|[<%$*{])[^\s\\/"'`]+/i;
const SECRET = [
  /-----BEGIN [A-Z ]*PRIVATE KEY-----/,
  /\bgh[pousr]_[A-Za-z0-9]{20,}/,
  /\bgithub_pat_[A-Za-z0-9_]{20,}/,
  /\bsk-[A-Za-z0-9_-]{24,}/,
  /\bAKIA[A-Z0-9]{16}\b/,
  /\bAIza[A-Za-z0-9_-]{30,}/,
  /\bxox[abprs]-[A-Za-z0-9-]{10,}/,
  /\b(?:password|passwd|secret|token|api_?key|license_?key)\b["']?\s*[:=]\s*["'][A-Za-z0-9+/=_-]{16,}["']/i,
];
const FORBIDDEN_FILE = /(?:^|\/)(?:\.dotnet|\.cache|\.secrets|bin|obj|publish|Releases)\/|^docs\/design\/local\//i;

function localTerms(root) {
  const terms = [os.userInfo().username, os.hostname()];
  const extra = path.join(root, '.secrets', 'forbidden.txt');
  if (fs.existsSync(extra)) terms.push(...fs.readFileSync(extra, 'utf8').split(/\r?\n/));
  return terms.map((t) => t.trim().toLowerCase()).filter(Boolean);
}

// 中身を確かめて同梱を許可したバイナリ（2026-11-26 ユーザー承認の仕組み）。
// 1行に「SHA-256 パス」。パスと中身の両方が一致した物だけ通す（中身が1バイトでも変われば再び止まる）。
// 足す時は、画像に文字の埋め込み・ユーザー名・パスが無いことを確かめてから、ユーザーの承認を得て書く。
function allowedBinaries(root) {
  const file = path.join(root, 'scripts', 'allowed-binaries.txt');
  if (!fs.existsSync(file)) return new Set();
  return new Set(fs.readFileSync(file, 'utf8').split(/\r?\n/)
    .map((l) => l.trim()).filter((l) => l && !l.startsWith('#'))
    .map((l) => l.split(/\s+/)).filter((p) => p.length === 2)
    .map(([hash, name]) => `${hash.toLowerCase()} ${name}`));
}

function findProblems(text, terms) {
  const found = [];
  const lower = text.toLowerCase();
  if (terms.some((t) => lower.includes(t))) found.push('ユーザー名・PC名・登録した禁止語');
  if (USER_PATH.test(text)) found.push('ユーザー名入りの絶対パス');
  if ((text.match(EMAIL) ?? []).some((m) => !ALLOWED_EMAIL.test(m))) found.push('公開用でないメールアドレス');
  if (SECRET.some((r) => r.test(text))) found.push('秘密値の形式');
  return found;
}

function checkCommit(terms, allowed) {
  const errors = [];
  for (const kind of ['GIT_AUTHOR_IDENT', 'GIT_COMMITTER_IDENT']) {
    const ident = git('var', kind).toString();
    const email = /<([^>]*)>/.exec(ident)?.[1] ?? '';
    if (!/@users\.noreply\.github\.com$/i.test(email)) errors.push(`${kind}: noreply ではない`);
    for (const p of findProblems(ident.replace(/<[^>]*>/, ''), terms)) errors.push(`${kind}: ${p}`);
  }
  const names = git('diff', '--cached', '--name-only', '-z', '--diff-filter=ACMRT').toString().split('\0').filter(Boolean);
  for (const name of names) {
    // 検出した語がファイル名に入っていても表示しない
    if (findProblems(name, terms).length) { errors.push('ファイル名に禁止された情報'); continue; }
    if (FORBIDDEN_FILE.test(name)) { errors.push(`${name}: コミット禁止の場所`); continue; }
    const body = git('show', `:${name}`);
    // アイコン等のバイナリと UTF-16 は中身を検査できないので、許可した物（パスと SHA-256 が一致）以外は通さない
    if (body.includes(0)) {
      const hash = crypto.createHash('sha256').update(body).digest('hex');
      if (!allowed.has(`${hash} ${name}`)) errors.push(`${name}: バイナリ（同梱の可否を確認してから scripts/allowed-binaries.txt で許可する）`);
      continue;
    }
    for (const p of findProblems(body.toString('utf8'), terms)) errors.push(`${name}: ${p}`);
  }
  return errors;
}

function checkMessage(file, terms) {
  const text = fs.readFileSync(file, 'utf8');
  return findProblems(text, terms).map((p) => `コミット文: ${p}`);
}

function main([mode, file]) {
  const root = git('rev-parse', '--show-toplevel').toString().trim();
  const terms = localTerms(root);
  let errors;
  if (mode === 'commit') errors = checkCommit(terms, allowedBinaries(root));
  else if (mode === 'message' && file) errors = checkMessage(file, terms);
  else throw new Error('使い方: check-secrets.js commit | message <file>');
  for (const e of errors) console.error(`commit 停止: ${e}`);
  return errors.length ? 1 : 0;
}

try {
  process.exitCode = main(process.argv.slice(2));
} catch (e) {
  console.error(`commit 停止: 検査を実行できない (${e.name})`);
  process.exitCode = 1;
}
