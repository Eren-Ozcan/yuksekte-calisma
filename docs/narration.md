# Narration transcript and timeline

Source: `audio/narration_full_mix.aif`, originally "Yüksekte Çalışma.aif" (2:08, 192 kHz float stereo).
Transcribed with faster-whisper (medium, Turkish); verify wording against the script.
SFX notes come from loudness and frequency analysis, not from listening: they are guesses.

Times here are where whisper places each line in the mix. The cue times the film uses were re-checked against the separated voice on 2026-12-09 and differ by up to 1.3 s (harness 30.7, dirty 35.2, nobody 56.6, kick 108.4, cut 109.3, nightmare 119.0, end 126.3): `Assets/Settings/CueTable.asset` and DESIGN 6 are the reference.

| Time (s) | Line (Turkish, as spoken) | Scene beat / SFX guess |
|---|---|---|
| 0-5 | (no speech) | Quiet opening ambience |
| 5.6 | Bugün hava rüzgarlı ve yer yer yağmur yağıyor. | Rain and wind bed starts (~10 s, runs to ~104 s) |
| 9.4 | Sağ elini açıyorsun, avuç içine düşen damlaları hissediyorsun. | Interaction: open right hand, raindrops on palm |
| 13.9 | Kafanı kaldırıyorsun çalıştığın fabrika karşında ama biraz uzakta. | Look up: factory across the gap |
| 18.9 | Saatine bakıyorsun, mesain henüz dolmamış derken etrafına bakıyorsun. | Interaction: look at wristwatch |
| 24.7 | Bir inşaattasın, burada ne işin var, neden yalnızım diye düşünüyorsun. | Look around: empty construction site |
| 30.1 | Hemen yanında emniyet kemeri duruyor, eline alıyorsun emniyet kemerini. | Interaction: pick up harness |
| 34.8 | Yağlı, oldukça kirli, rüzgar ensenden vuruyor, tüylerin ürperiyor. | Wind gust from behind |
| 41.4 | Karşıya geçmen gerekiyor çünkü fabrikaya ulaşmak için başka yol yok. | |
| 45.5 | Sana yardım edecek tek şey bir kalas, evet tek şey bir kalas. | Plank revealed |
| 50.8 | Ayağını kaldırıyorsun, kalasın üstüne çıkıyorsun, çıkmaman gerektiğini hissediyorsun. | Interaction: step onto plank |
| 55.9 | Ama kimse dur demiyor, kimse senden çalışma izni istemiyor. | |
| 62.6 | Kimse "yüksekte çalışıyorsun, izin almadan çıkamazsın" demiyor. | Confirmed 2026-12-08 from the separated voice track (Demucs), which transcribes cleanly |
| 68.4 | Kimse koruyucu donanımlarına bile bakmadı. | |
| 71.4 | Ya, işte böyle. | |
| 73.3 | Kendinle baş başasın ve acele etmen gerekiyor. | |
| 76.3 | Kalas ıslak ve kaygan, bu yüzden ayakkabının altı kayıyor. | Plank creak / slip |
| 80.7 | Bir ses var kafanın içinde. | Inner voices begin |
| 82.5 | Çıkma! | Voice A (warning) |
| 84.1 | Ama daha tanıdık bir ses de var. | |
| 86.3 | Bir şey olmaz. | Voice B (shortcut) |
| 87.3 | Ama sistem yok. | A |
| 88.9 | Sisteme gerek yok, iki dakikada geç işte karşıya. | B |
| 92.3 | Önceliğin, güvenliğin. | A |
| 94.0 | İşine karışan kimse yok. | B. Confirmed 2026-12-08 from the per-line voice clip (`audio/staging/voice/`) |
| 95.9 | Sen dikkat edersin zaten. | B |
| 97.6 | Bir adım daha atıyorsun. | Forced step |
| 99.2 | Durduramıyorsun kendini. | |
| 100.8 | Güvenli olmadığını biliyorsun ama engel olamıyorsun. | |
| 103.9 | Bacakların titremeye başlıyor, kalas sallanıyor. | Plank sway |
| 106.6 | Tam ağırlığını öne verdiğin anda sarsılıyorsun. | Loudest point (~106-109 s): fall |
| ~110 | (near silence) | Black-out |
| 112.3 | Hayatım... Hayatım, uyan. | A faint first "Hayatım" at 112.4 s, the clear one at 113.6 s |
| 113.6 | (continues) | Bedroom, dry indoor sound |
| 115.8 | Alarm çalmamış, geç kaldın. Hadi. | |
| 117.7 | Oh, kabusmuş. | |
| 121.8 | Vücudunu yokluyorsun. | Interaction: check own body |
| 124.0 | İyisin, iyi. | |
| 125.9 | İyisin. | End (~128 s) |

## Sound events detected (AudioSet tagger, 2 s windows)

Tool: `audio-listen` skill (`~/.claude/skills/audio-listen/tools/listen.py`; model MIT/ast-finetuned-audioset-10-10-0.4593, venv `C:\Users\ereno\.venvs\audio-tag`).
More reliable than the loudness guesses above, but speech dominates most windows, so quiet SFX under the voice may be missed. Scores are 0-1.

| Time (s) | Detected | Reading |
|---|---|---|
| 0-5 | Raindrop, rain on surface, rain, thunder (0.20 at 4 s) | Opening: rain with distant thunder before the first line |
| 8-9 | Rain 0.30, raindrop 0.24 | Rain swell under "avuç içine düşen damlalar" |
| 12-13 | Plop 0.19 | Drops landing on the palm |
| 24, 76-77 | Liquid, drip, pour | Water dripping / wet plank |
| 42-43, 86-88, 99 | Music 0.17-0.26 | Low tension music bed, strongest during the inner voices |
| 55-56 | Rain 0.46, thunderstorm 0.23, thunder 0.20 | Storm swell after stepping onto the plank |
| 70 | Sigh 0.22, gasp 0.09 | Breath / sigh ("Ya, işte böyle") |
| 79-80 | Rain 0.40, thunderstorm 0.29 | Storm swell when the plank gets slippery |
| 105 | Explosion 0.19, burst/pop 0.07 | Impact hit: the jolt, start of the fall |
| 108-110 | Thunder 0.39, rain 0.38, thunderstorm 0.31 | Thunder crash during the fall, then cut |
| 111 | Sound effect 0.07, speech drops | Transition / black-out |
| 112-114 | Female speech 0.07-0.08 | Second voice: a woman says "Hayatım, uyan" |
| 118-123 | Gasp 0.32, sigh 0.24 | Waking up breathless, relief sighs |
| 127 | Silence | End |

No alarm clock, wind, plank creak or footsteps were detected; they may be absent or hidden under the voice.
