Type: Changed
Summary: The drive speed test does three passes (one big file, smaller files, many tiny files) and never runs longer than 30 seconds. A quick first write finds the drive speed and the files are sized from it, with a fixed ceiling on how much is written. Drives are never pre-ticked.
Breaking: no
