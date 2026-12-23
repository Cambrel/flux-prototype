"""Makes a small nasty custom level (own work, silent-ish click track) for the hidden checks: old format, own scenery, fake notes, player carried and turned."""
import json, os, subprocess, sys
out = sys.argv[1]; os.makedirs(out, exist_ok=True); bpm = 120
subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', '-f', 'lavfi', '-i', "sine=frequency=220:beep_factor=4:duration=40", '-c:a', 'libvorbis', os.path.join(out, 'song.egg.ogg')], check=True)
os.replace(os.path.join(out, 'song.egg.ogg'), os.path.join(out, 'song.egg'))
subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', '-f', 'lavfi', '-i', 'color=c=0x203040:s=256x256', '-frames:v', '1', os.path.join(out, 'cover.png')], check=True)
notes = [{'_time': b, '_lineIndex': (b * 3) % 4, '_lineLayer': b % 3, '_type': b % 2, '_cutDirection': 8} for b in range(6, 66)]
for n in notes:      # the map paints its notes: green and orange, later both nearly the same violet
    if n['_time'] >= 10: n['_customData'] = {'_color': ([0.1, 0.8, 0.2, 1], [1, 0.5, 0, 1])[n['_type']] if n['_time'] < 16 else ([0.5, 0.1, 1, 1], [0.55, 0.15, 1, 1])[n['_type']]}
fakes = [{'_time': 6 + i * 0.05, '_lineIndex': i % 4, '_lineLayer': i % 3, '_type': i % 2, '_cutDirection': 8, '_customData': {'_fake': True, '_interactable': False, '_position': [i % 40 - 20, 3]}} for i in range(900)]
move = [{'_time': 0, '_type': 'AssignPlayerToTrack', '_data': {'_track': 'player'}},
        {'_time': 8, '_type': 'AnimateTrack', '_data': {'_track': 'player', '_duration': 24, '_position': [[0, 0, 0, 0], [6, 3, 30, 1, 'easeInOutSine']], '_rotation': [[0, 0, 0, 0], [0, 60, 12, 1, 'easeInOutSine']]}}]
env = [{'_id': 'Environment', '_lookupMethod': 'EndsWith', '_active': True}, {'_geometry': {'_type': 'Cube', '_material': {'_shader': 'Standard', '_color': [0.2, 0.5, 0.9]}}, '_position': [0, 4, 60], '_scale': [20, 20, 2]}]
json.dump({'_version': '2.2.0', '_notes': sorted(notes + fakes, key=lambda n: n['_time']), '_obstacles': [], '_events': [], '_customData': {'_customEvents': move, '_environment': env}}, open(os.path.join(out, 'Hard.dat'), 'w'))
json.dump({'_version': '2.2.0', '_notes': [], '_obstacles': [], '_events': [], '_customData': {}}, open(os.path.join(out, 'Easy.dat'), 'w'))
d = lambda n, r, req: {'_difficulty': n, '_difficultyRank': r, '_beatmapFilename': n + '.dat', '_noteJumpMovementSpeed': 12, '_noteJumpStartBeatOffset': 0, '_customData': {'_requirements': req}}
json.dump({'_version': '2.0.0', '_songName': 'FLUX CHECK MAP', '_songSubName': '', '_songAuthorName': 'test', '_levelAuthorName': 'test', '_beatsPerMinute': bpm, '_shuffle': 0, '_shufflePeriod': 0.5, '_previewStartTime': 0, '_previewDuration': 5,
           '_songFilename': 'song.egg', '_coverImageFilename': 'cover.png', '_environmentName': 'DefaultEnvironment', '_songTimeOffset': 0,
           '_difficultyBeatmapSets': [{'_beatmapCharacteristicName': 'Standard', '_difficultyBeatmaps': [d('Easy', 1, []), d('Hard', 5, ['Noodle Extensions', 'Chroma'])]}]}, open(os.path.join(out, 'Info.dat'), 'w'))
