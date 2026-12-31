# How Pro works

Pro adds Export (PDF report, text, setup file and screenshots), company name and logo, the Custom guide and beta updates.
Everything else, including all tests, is free without it. Pro costs nothing today. It may cost money later.
If USB-Helper gets its own store, we plan to move existing Pro there and will do our best, but can't guarantee it. [Using USB-helper](usage.md#unlock) shows where to get it.

## Three ways to get it

| Way | Who | What happens |
|---|---|---|
| Microsoft Store add-on | The Store version | Microsoft handles the purchase. The app asks Windows whether you own it. No GitHub sign-in, no code |
| Sign in with GitHub | All other versions | See below |
| A key (code) made by hand | Someone without GitHub, by asking the maintainer | Help > Unlock Pro with key. No sign-in. Not offered in a locked Store version |

The Store version and the other versions are separate: Pro in one does not give Pro in the other.

## Sign in with GitHub

1. The app shows a one-time code. You paste it on github.com and approve.
2. The app gets a sign-in token that allows reading your email addresses, and sends it once to the Pro server.
3. The server asks GitHub for your username and verified email, signs a Pro code for that email, and does not keep
   the token.
4. The app saves the email and code in its settings.

Signing in again with the same email gives the same code, unless the code has been retired.

## How a code is checked

On your computer, at every start, without the internet. The app holds only the public half of the key for sign-in
codes, so it can check a code but not make one. A code works with its own email only. It is not tied to one computer
and does not expire.

## Retired codes and blocked people

The maintainer can retire a code (after a mistake or a test) or block a person who misuses Pro. At start, an app that
has or had a code fetches the list of retired codes. The list holds only fingerprints of codes. The app remembers it,
so it also applies offline. A blocked person cannot sign in again until unblocked.

## If something is down

| Problem | Effect |
|---|---|
| Pro server or internet down | Pro that is already unlocked keeps working. New GitHub sign-ins fail and can be tried again |
| GitHub down | The same |
| Microsoft Store down | Pro already confirmed keeps working. Buying has to wait |

## What this does not protect against

USB-helper is open source and checks Pro on your own computer, so it is a friendly lock, not strong copy protection.
A changed or self-built copy can skip the check. Codes made by hand rely on a weaker method than sign-in codes. A
retired code keeps working on a computer that never gets the new list.

## Personal data

The [privacy policy](../PRIVACY.md) says what is saved, why, for how long and how to have it removed.

## For the maintainer

The steps for running Pro, and what to do when something breaks, are kept in a private place by the maintainer.
