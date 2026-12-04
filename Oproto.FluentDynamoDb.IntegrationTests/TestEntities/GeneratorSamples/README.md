# Generator samples

Entities that exercise source generator branches no other IntegrationTests entity reaches, for example enum, `DateOnly`/`TimeOnly`, `char`/`TimeSpan`, complex and compound discriminators, default and lazy blob providers, constant keys. They are compile-time only: no test uses them and none needs DynamoDB.

`scripts/generated-output-diff.sh` includes this project, so a generator refactor that changes the output for any of these entities shows up in its comparison.

Each file holds one type and is named after it.
