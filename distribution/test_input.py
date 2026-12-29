"""Synthetic input only. No microphone, audio device, model provider or real chat."""
import asyncio
from array import array
from pathlib import Path
import sys
import time
from unittest.mock import patch
import wave

from conversation import speech_input as speech
from integration import manual_speech as pipe


def check(value, message):
    if not value:
        raise AssertionError(message)


def denied(lines, expected, joined):
    with patch.object(pipe,'capture',side_effect=AssertionError('Unexpected microphone')) as capture, \
         patch.object(pipe,'join_job',return_value=joined):
        try:
            remaining=iter(lines)
            pipe.run_pipe(lambda:next(remaining),lambda *a,**kw:None)
        except speech.SpeechError as exc:
            check(str(exc)==expected, str(exc))
        else:
            raise AssertionError('Capture consent missing')
        capture.assert_not_called()


def main(out):
    check(speech.manual_ready(),'Pinned offline decoder unavailable')
    denied(['check test'], 'isolation_failed', False)
    denied(['check test','cancel'],'confirmation_required',True)
    try:
        asyncio.run(speech.transcribe_pcm(bytes(160000),'zh'))
    except speech.SpeechError as exc:
        check(str(exc)=='too_quiet','Silence guard')
    else:
        raise AssertionError('Silence accepted')
    print('PASS recording confirmation and silence guards')
    for language,locale in [('zh','zh-CN'),('ja','ja-JP')]:
        # The known bilingual morning clip is already part of this release.
        sample=out/'conversation/.voice_cache/gsv-v5turbo-v1'/('morning.'+locale+'.wav')
        with wave.open(str(sample),'rb') as wav:
            check(wav.getframerate()==48000 and wav.getnchannels()==1,'Recording format')
            pcm=array('h',wav.readframes(240000))
        data=array('h',(sum(pcm[j:j+3])//3 for j in range(0,len(pcm)-2,3))).tobytes()
        messages=[]
        def capture(_dll,report):
            report('recording')
            return data.ljust(160000,b'\0')
        commands=iter(('check test','record-once-'+language+'-5'))
        start=time.monotonic()
        with patch.object(pipe,'join_job',return_value=True), patch.object(pipe,'capture',capture):
            pipe.run_pipe(lambda:next(commands),lambda name,**kw:messages.append((name,kw)))
        check([name for name,_ in messages]==['ready','recording','transcribing','draft'],'Unexpected events')
        draft=messages[-1][1]
        check(draft['requires_confirmation'] and draft['language']==language and draft['text'].strip(),'Missing draft')
        print('PASS',locale,'unsent local draft,',len(draft['text']),'characters,',round(time.monotonic()-start,2),'s')


if __name__=='__main__':
    main(Path(sys.argv[1]))
