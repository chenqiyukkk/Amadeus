'use strict';
// node tests/interaction-clip.cjs [--stage]
// The event targets are fictional. No mouse movement, cursor reads or desktop dependencies.
const assert = require('node:assert/strict');
const { runClip } = require('./dialogue.cjs');

const state = (durationMs, state, text = '', mood = 'neutral', action = 'none') =>
  ({ durationMs, state, text, action, mood, reaction: 'none' });
const pointer = (ms, type, detail, reaction) =>
  ({ ...state(ms, 'idle'), input: { type, detail }, reaction });
function icon(id, normalizedX, normalizedY, pause) {
  const target = { targetId: id.repeat(32), normalizedX, normalizedY };
  return [
    pointer(1800, 'orbit', { phase: 'enter', ...target }, 'icon'),
    pointer(pause, 'orbit', { phase: 'leave', ...target }, 'none'),
  ];
}
const shoulder = { normalizedX: .36, normalizedY: .58 };
const plan = [
  state(1300, 'idle'),
  ...icon('a', .15, .26, 880),
  // Give each target its own response after the page's 2.5 s gesture cooldown.
  ...icon('b', .85, .39, 900),
  pointer(1100, 'hover', { targetId: 'actor', ...shoulder }, 'near'),
  pointer(1650, 'tap', shoulder, 'tap'),
  pointer(500, 'leave', { targetId: 'actor' }, 'none'),
  state(1450, 'listening'),
  state(1500, 'thinking'),
  state(2960, 'speaking', '先把条件列出来吧。', 'neutral', 'raise_hand'),
  state(2640, 'speaking', '别硬撑，休息一下吧。', 'caring'),
  state(2190, 'speaking', '果然被我猜中了。', 'proud'),
  state(2190, 'speaking', '不行，我不同意。', 'refusal'),
  state(2780, 'speaking', '才不是特意在等你呢。', 'tsundere'),
  state(1440, 'idle'),
];

// This function runs in the isolated tab. Only the detached recorder canvas
// receives the sample icon and marker. The page reports its own reactions.
function overlay() {
  function drawIcon(g, left) {
    g.beginPath();
    g.roundRect(-33, -33, 66, 66, 17);
    g.fillStyle = left ? '#6184ac' : '#548b8b';
    g.fill();
    g.lineWidth = 1.5;
    g.strokeStyle = '#dff5ff95';
    g.stroke();
    g.lineJoin = 'round';
    g.lineWidth = 3;
    g.strokeStyle = '#edf9ff';
    g.stroke(new Path2D(left
      ? 'M-17 -19H7L17 -9V19H-17ZM7 -19V-9H17M-10 -4H-3M-10 9H6'
      : 'M-20 -16H20V16H-20ZM-20 10L-9 -1L1 9L9 2L20 12M8 -8H9'));
  }
  function paint(g, cue, age) {
    const input = cue.input;
    const reaction = document.body.dataset.reaction || null;
    if (!input || input.type === 'leave' || input.detail.phase === 'leave') return [reaction, 0];
    const { type, detail: { normalizedX: x, normalizedY: y } } = input;
    const tap = type === 'tap';
    if (tap && age >= 460) return [reaction, 0];
    g.save();
    g.translate(Math.round(x * g.canvas.width), Math.round(y * g.canvas.height));
    if (type === 'orbit') drawIcon(g, x < .5);
    const progress = tap ? Math.min(1, Math.max(0, age / 460)) : 0;
    g.globalAlpha = 1 - progress;
    g.lineCap = 'round';
    g.strokeStyle = '#142639';
    g.lineWidth = 4;
    const mark = new Path2D('M-13 0H-6M6 0H13M0 -13V-6M0 6V13');
    g.stroke(mark);
    g.strokeStyle = tap ? '#ffda89' : '#f5fbff';
    g.lineWidth = 2;
    g.stroke(mark);
    g.beginPath();
    g.arc(0, 0, 2.4, 0, 2 * Math.PI);
    g.fillStyle = '#ffda89';
    g.fill();
    if (tap) {
      g.beginPath();
      g.arc(0, 0, 9 + 19 * progress, 0, 2 * Math.PI);
      g.stroke();
    }
    g.restore();
    return [reaction, 1];
  }
  return { paint, columns: ['reaction', 'marker'] };
}

function check(trace) {
  const { elapsedMs, cues, frames, columns } = trace;
  assert.ok(elapsedMs >= 24000 && elapsedMs <= 29000, 'Unexpected clip length');
  const reaction = columns.indexOf('reaction'), marker = columns.indexOf('marker');
  trace.overlay = 'Synthetic marker and anonymous sample icons on recording canvas only';
  for (const [i, cue] of cues.entries()) {
    const rows = frames.filter(f => f[2] === i);
    assert.ok(rows.every(f => f[5] === cue.mood), 'Unexpected mood at cue ' + i);
    assert.ok(rows.every(f => ['none', 'icon', 'near', 'tap'].includes(f[reaction])), 'Missing data-reaction');
    const response = rows.filter(f => f[reaction] === cue.reaction);
    assert.ok(response.length >= 2, 'Missing ' + cue.reaction + ' response at cue ' + i);
    cue.reactions = [...new Set(rows.map(f => f[reaction]))];
    cue.responseMs = [response[0][0], response.at(-1)[0]];
    cue.markerDraws = rows.filter(f => f[marker]).length;
    assert.equal(cue.markerDraws > 0, cue.reaction !== 'none', 'Unexpected marker visibility at cue ' + i);
    if (cue.reaction === 'tap') {
      assert.ok(rows.at(-1)[0] - cue.startMs >= 1400 && !rows.at(-1)[marker], 'Truncated tap observation');
    }
  }
}

runClip({ plan, name: 'Interaction', overlay, check })
  .catch(error => { console.error(error); process.exitCode = 1; });
