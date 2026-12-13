// PURPOSE: Mapperly (compile-time) mapper, static partial class. Sprint 1 "DAL with mapping".
//   Document -> DocumentResponseDto   (CategoryName from Category.Name, HasFile from StorageKey)
//   Category -> CategoryResponseDto
//   Tag      -> TagResponseDto
//   Document -> ProcessingStatusDto / DocumentIndexingDto / SummaryStatusDto
//               These need the JobState -> API string translation listed in StatusDtos.cs,
//               so write them by hand in this class.
