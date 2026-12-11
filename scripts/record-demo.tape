# The demo at the top of README.md, played by scripts/record-demo.sh, which says what the recording
# needs. Keep it under a minute.

Output demo.gif

Set Shell bash
# Narrow enough that the text is still readable once GitHub fits the picture to the README.
Set FontSize 18
Set Width 900
Set Height 500
Set Padding 20
Set Framerate 12
Set TypingSpeed 40ms

# The hidden "echo $?" after each of the three netpace runs is how record-demo.sh learns that it
# succeeded. netpace exits 0 when a test fails unless given --fail-on, hence the hidden alias.

# An earlier run, off camera, so the log shown at the end has more than the one row.
Hide
Type "alias netpace='netpace --fail-on partial'"
Enter
Wait
Type "netpace --csv --file netpace.csv --quiet"
Enter
Wait@90s
Type "echo $? >> exit-codes; clear"
Enter
Wait
Show

Sleep 1s
Type "netpace"
Enter
Wait@90s
Sleep 4s
Hide
Type "echo $? >> exit-codes; clear"
Enter
Wait
Show

Type "# From cron, every fifteen minutes"
Enter
Type "netpace --csv --file netpace.csv"
Enter
Wait@90s
Sleep 3s
Hide
Type "echo $? >> exit-codes; clear"
Enter
Wait
Show

Type "cut -d, -f1,4,12 netpace.csv"
Enter
Wait
Sleep 6s
