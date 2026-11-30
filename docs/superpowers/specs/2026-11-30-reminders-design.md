# Reminders: water, walking, stretching, eyes

Approved 2026-11-30.

## Why

People who sit at Noch all day forget to drink, move and rest their eyes. The notch is already where they look, so a gentle reminder there, with a small animation, is easy to notice and easy to wave away.

## What

Four built-in reminders. Each can be switched on or off and given its own interval. All are off until switched on in Settings, under Reminders.

| Reminder | Default interval | Animation (5×5 dots) |
|---|---|---|
| Drink some water | 45 min | a glass filling, blue |
| Get up and walk | 60 min | a figure stepping, green |
| Stretch | 90 min | arms rising and lowering, orange |
| Rest your eyes (look far away for 20 s) | 20 min | an eye that looks around and blinks |

The interval can be 20, 30, 45, 60, 90 or 120 minutes.

- Time counts only while the PC is in use. After 5 minutes with no input, the clocks stop.
- A break of 10 minutes or more counts as having moved and rested, so walk, stretch and eyes start over. Water only pauses.
- A due reminder waits while any of these is going on:
  - a focus block is running (it comes at the break instead);
  - something is full screen;
  - a calendar meeting is happening now;
  - listening in is on;
  - a voice question is on show;
  - an agent is waiting on the user.
- Only one reminder is shown at a time. If several are due, the most overdue comes first.
- The card shows the animation, the reminder and how long it has been, with **Later** (asks again in 10 minutes) and **Done** (starts that clock again). The usual soft tone plays if sounds are on. It stays until one of the two is pressed. Reminders that fall due while it is up join it as more rows, each with its own buttons (changed 2026-11-30 at the user's request).
- Counters live in memory, so restarting Noch starts every clock again.

## Approaches

- **A reminder is one more kind of Noch message (chosen).** It reuses the notice queue, so it waits behind approvals, questions and anything more urgent, and looks like the rest of the notch.
- **Its own window or panel.** Rejected: it would fight the notch for the same place, and the priority rules would have to be rebuilt.
- **Windows toast notifications.** Rejected: they leave the notch, and Focus Assist can silence them.

## Decisions made by the builder

- The timing rules live in `Noch.Core` (`Reminders`), so they can be tested without the UI.
- The card's picture is a `Dots` value passed through `Notice.Icon`.
- The new `NoticeKind.Reminder` sits just above Info in urgency.
