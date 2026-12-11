---
title: "Discriminator Pattern Matching"
category: "reference"
order: 7
keywords: ["discriminator", "pattern", "wildcard", "MatchesEntity", "stream", "projection", "multi-entity", "matching rules"]
related: ["../advanced-topics/Discriminators.md", "../advanced-topics/StreamConversion.md", "AttributeReference.md"]
---
[Documentation](../README.md) > [Reference](README.md) > Discriminator Pattern Matching

# Discriminator Pattern Matching

This page defines what a discriminator pattern such as `USER#*` or `INVOICE#*#LINE#*` matches. Four places evaluate a pattern against the stored discriminator text (the key), and all four give the same answer:

| Place | Where it runs |
|-------|---------------|
| The entity | The generated `MatchesEntity` of an entity that has `DiscriminatorPattern` |
| The stream mapper | The generated `FromDynamoDbStream` of an entity with `[GenerateStreamConversion]` |
| The projection mapper | The generated `FromDynamoDb` of a `[DynamoDbProjection]` of such an entity |
| The stream router | `DiscriminatorStreamProcessorBuilder`, for `For<T>(pattern)` and `table.OnStream(record).For<T>()` |

The tests run every pattern of a corpus against every key made for it, through all four places and through a small matcher written from this page. Every row of the table at the end of this page is a test too.

## Terms

- **Key**: the text of the discriminator attribute (`sk`, `entity_type`, ...). It is a string. Comparison is ordinal and case-sensitive, in every culture: `user#1` does not match `USER#*`.
- **Wildcard**: `*`. It stands for any text, also for no text, except where rule 3 says otherwise.
- **Part**: a run of literal characters between wildcards. `INVOICE#*#LINE#*` has the parts `INVOICE#` and `#LINE#`. Empty runs are not parts, so `A**B` has the parts `A` and `B`.
- **Anchored**: a pattern that does not start with a wildcard. Its first part is the start of the key.
- **Repeated part**: in an anchored pattern, a later part that is also written inside the first part. In `EMPLOYEE#*#` the second part `#` is a repeated part, because `EMPLOYEE#` contains it. In `INVOICE#*#LINE#*` the part `#LINE#` is not (`INVOICE#` does not contain it).

Every place answers yes or no for every text, including the empty text. None of them throws.

## Rules

A key matches a pattern when the rule for the pattern's shape holds.

### Rule 1: the shape of the pattern

| Shape | Rule |
|-------|------|
| No wildcard | The key equals the pattern |
| One wildcard, at the start (`*text`) | The key ends with `text` |
| One wildcard, at the end (`text*`) | The key starts with `text` |
| Two wildcards, one at each end (`*text*`) | The key contains `text` |
| Every other shape (`A*B`, `A*B*`, `*A*B*`, `**`, `**A`, `***`) | Rules 2, 3 and 4 all hold |

`*` alone is the shape `*text` with an empty text, so it matches every key. `**` has no part, so rules 2, 3 and 4 hold for every key and it matches every key.

### Rule 2: the parts are in order and do not overlap

Place the parts from left to right.

1. If the pattern is anchored, the key starts with the first part.
2. Every other part (and the first part of a pattern that starts with a wildcard) is searched from the end of the part placed before it, and the first place where it is found is its place. For the first part of a pattern that starts with a wildcard, the search starts at the beginning of the key.

Every part has to be found. A part never overlaps the one before it, so `INVOICE#LINE#1` does not match `INVOICE#*#LINE#*`: `#LINE#` would reuse the `#` that ends `INVOICE#`. The order of the parts is the order of the pattern, so `LINE#1#INVOICE#` does not match it either.

An empty wildcard is allowed by rule 2: `INVOICE##LINE#1` matches `INVOICE#*#LINE#*`, because `#LINE#` starts right after `INVOICE#`. Rule 3 is the exception.

### Rule 3: a repeated part has text on both sides (the one-plus rule)

Rule 3 applies to an anchored pattern, and only to a repeated part. Let *first* be the first part and *length* its number of characters.

- The repeated part is found at or after position *length* + 1, which is one character after the end of the first part. The wildcard between the first part and the repeated part is not empty.
- Unless the repeated part is the last part and the pattern ends with a literal, the place where the repeated part is found is not the last character of the key. For a repeated part of one character, such as `#`, this means the wildcard after it is not empty. For a repeated part of two characters or more, this condition always holds.

A pattern that ends with a literal (`EMPLOYEE#*#`) is the trailing bare separator case. Its last part may be the last character of the key, so `EMPLOYEE#abc#` matches. The wildcard before that part is still not empty, so `EMPLOYEE##` does not match.

Rule 3 does not apply to a part that is not a repeated part (`INVOICE##LINE#1` matches `INVOICE#*#LINE#*`), to a pattern that starts with a wildcard (`*A*A*` matches `AA`), or to a wildcard at the end of the pattern (`USER#*` matches `USER#`).

### Rule 4: the end of the key

Rule 4 applies to a pattern that ends with a literal (no wildcard at the end). The key ends with the last part of the pattern, exactly as it is written in the pattern. No separator is added: `USER#*#PROFILE` needs a key that ends with `#PROFILE`, `ORDER*END` needs a key that ends with `END`.

A pattern that ends with a wildcard has no rule for the end of the key: the last part may be followed by any text (`INVOICE#*#LINE#*` matches `INVOICE#1#LINE#2`). When the pattern ends with a literal, text after that literal is not allowed (`INVOICE#*#LINE` does not match `INVOICE#1#LINE#2`).

### Rules 2, 3 and 4 together

All three rules have to hold. Rule 3 searches a repeated part on its own, from position *length* + 1 and not from the end of the part before it, so it can find a different place than rule 2 does. For `PREFIX#*#*#`, rule 2 places the second and the third part at two different `#` after `PREFIX#`, and rule 3 asks for at least one character between `PREFIX#` and the first of them.

## What is not part of the pattern rule

- **A missing attribute.** `MatchesEntity` returns false when the discriminator attribute is missing or has no string value. The projection mapper throws `DiscriminatorMismatchException`. The stream mapper does not validate an image that has no discriminator attribute. The router treats the record as an unknown type (`OnUnknownType`).
- **Key attributes.** `MatchesEntity` also requires the partition key and sort key attributes of the entity to be present.
- **Several entities in one table.** `MatchesEntity` of an entity that overlaps with another entity of its table adds two more checks after the pattern. An exclusion guard returns false for an item that belongs to a more specific pattern, and a compound constraint tests the other key attribute (`pk` for a discriminator on `sk`). A constraint on a cross-key pattern with an inner wildcard (`ORG::*::ROLE::*`) tests the whole pattern under the rules of this page, so a `pk` that only starts with `ORG::` (`ORG::o::OTHER::x`) does not satisfy it. A guard fires when the item matches the more specific pattern under the rules of this page. An item that matches the more specific pattern is claimed by that entity and not by the less specific one, and an item that does not match it is not excluded because of it. The stream mapper, the projection mapper and the router evaluate only their own pattern. The router tries the registrations in the order they were added, and the first match wins, so register the more specific pattern first.
- **Build-time validation.** The `[DynamoDbTable]` attribute reports `DISC003` for a pattern whose wildcards are not at the start or end, or that does not end with a wildcard when it has more than one (`A*B`, `EMPLOYEE#*#`, `**A`). `For<T>(pattern)` takes any pattern, and the rules above apply to it.

## Examples

Each row is a test. The key `<empty>` is the empty text. The rule column names the rule that decides the row.

| # | Pattern | Key | Match | Rule |
|---|---------|-----|-------|------|
| 1 | `USER` | `USER` | yes | 1 |
| 2 | `USER` | `USER#1` | no | 1 |
| 3 | `USER#*` | `USER#1` | yes | 1 |
| 4 | `USER#*` | `USER#` | yes | 1 |
| 5 | `USER#*` | `USER` | no | 1 |
| 6 | `USER#*` | `user#1` | no | 1 |
| 7 | `USER#*` | `<empty>` | no | 1 |
| 8 | `*#USER` | `A#USER` | yes | 1 |
| 9 | `*#USER` | `A#USER#1` | no | 1 |
| 10 | `*#USER#*` | `A#USER#1` | yes | 1 |
| 11 | `*#USER#*` | `USER#1` | no | 1 |
| 12 | `*` | `<empty>` | yes | 1 |
| 13 | `**` | `<empty>` | yes | 1 |
| 14 | `**` | `ANY#TEXT` | yes | 1 |
| 15 | `**A` | `xAy` | no | 4 |
| 16 | `*A` | `xAy` | no | 1 |
| 17 | `INVOICE#*#LINE#*` | `INVOICE#INV-1#LINE#2` | yes | 2 |
| 18 | `INVOICE#*#LINE#*` | `INVOICE##LINE#1` | yes | 2 |
| 19 | `INVOICE#*#LINE#*` | `INVOICE#1#LINE#` | yes | 2 |
| 20 | `INVOICE#*#LINE#*` | `INVOICE#A#LINE#B#LINE#C` | yes | 2 |
| 21 | `INVOICE#*#LINE#*` | `INVOICE#LINE#1` | no | 2 |
| 22 | `INVOICE#*#LINE#*` | `INVOICE#INV-1#LINE` | no | 2 |
| 23 | `INVOICE#*#LINE#*` | `INVOICE#INV-1` | no | 2 |
| 24 | `INVOICE#*#LINE#*` | `INVOICE#` | no | 2 |
| 25 | `INVOICE#*#LINE#*` | `ORDER#INV-1#LINE#2` | no | 2 |
| 26 | `INVOICE#*#LINE#*` | `LINE#INV-1#INVOICE#` | no | 2 |
| 27 | `*#A#*#B#*` | `X#A#Y#B#Z` | yes | 2 |
| 28 | `*#A#*#B#*` | `#A##B#` | yes | 2 |
| 29 | `*#A#*#B#*` | `#A#B#` | no | 2 |
| 30 | `*#A#*#B#*` | `X#B#Y#A#Z` | no | 2 |
| 31 | `*A*B*C` | `xAxBxC` | yes | 2 |
| 32 | `*A*B*C` | `xAxBxCz` | no | 4 |
| 33 | `*A*B*C` | `xCxBxA` | no | 2 |
| 34 | `INVOICE#*#LINE` | `INVOICE#1#LINE#2` | no | 4 |
| 35 | `INVOICE#*#LINE` | `INVOICE#LINE` | no | 2 |
| 36 | `A*B` | `AxBy` | no | 4 |
| 37 | `A*B` | `BA` | no | 2 |
| 38 | `CAP#*#*` | `CAP#a#b` | yes | 3 |
| 39 | `CAP#*#*` | `CAP#a#b#c` | yes | 3 |
| 40 | `CAP#*#*` | `CAP#a##b` | yes | 3 |
| 41 | `CAP#*#*` | `CAP##b` | no | 3 |
| 42 | `CAP#*#*` | `CAP#a#` | no | 3 |
| 43 | `CAP#*#*` | `CAP#a` | no | 3 |
| 44 | `CAP#*#*` | `CAP#` | no | 3 |
| 45 | `ORDER#*#*` | `ORDER#123#LINE1` | yes | 3 |
| 46 | `ORDER#*#*` | `ORDER#123#` | no | 3 |
| 47 | `ORDER#*#*` | `ORDER##LINE1` | no | 3 |
| 48 | `EMPLOYEE#*#` | `EMPLOYEE#abc123#` | yes | 3 |
| 49 | `EMPLOYEE#*#` | `EMPLOYEE#a#b` | no | 4 |
| 50 | `EMPLOYEE#*#` | `EMPLOYEE#a##` | yes | 3 |
| 51 | `EMPLOYEE#*#` | `EMPLOYEE##` | no | 3 |
| 52 | `EMPLOYEE#*#` | `EMPLOYEE#abc` | no | 3 |
| 53 | `EMPLOYEE#*#` | `EMPLOYEE#` | no | 3 |
| 54 | `NS:*:` | `NS:a:` | yes | 3 |
| 55 | `NS:*:` | `NS::` | no | 3 |
| 56 | `PREFIX#*#*#` | `PREFIX#a#b#` | yes | 2, 3 |
| 57 | `PREFIX#*#*#` | `PREFIX#a#b` | no | 2 |
| 58 | `PREFIX#*#*#` | `PREFIX#a#` | no | 2 |
| 59 | `A*A` | `AXA` | yes | 3 |
| 60 | `A*A` | `AA` | no | 3 |
| 61 | `A*A` | `A` | no | 2 |
| 62 | `A#*#A#*` | `A#x#A#y` | yes | 2 |
| 63 | `A#*#A#*` | `A#A#` | no | 2 |
| 64 | `*A*A*` | `AA` | yes | 2 |
| 65 | `*A*A*` | `A` | no | 2 |
| 66 | `A*A*` | `AA` | no | 3 |
| 67 | `INVOICE#*#LINE` | `INVOICE#1#LINE` | yes | 4 |
| 68 | `A*B` | `AxB` | yes | 4 |
| 69 | `USER#*#PROFILE` | `USER#42#PROFILE` | yes | 4 |
| 70 | `USER#*#PROFILE` | `USER#42#PROFILE#BACKUP` | no | 4 |
| 71 | `ORDER*END` | `ORDER#1END` | yes | 4 |
| 72 | `ORDER*END` | `ORDER#1END#` | no | 4 |
| 73 | `*A*B*C` | `xAxBxC` | yes | 4 |
