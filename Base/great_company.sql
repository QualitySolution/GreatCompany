/*M!999999\- enable the sandbox mode */ 
-- MariaDB dump 10.19-12.3.2-MariaDB, for Linux (x86_64)
--
-- Host: atlas.srv.qsolution.ru    Database: great_company
-- ------------------------------------------------------
-- Server version	10.11.15-MariaDB-deb12-log

/*!40101 SET @OLD_CHARACTER_SET_CLIENT=@@CHARACTER_SET_CLIENT */;
/*!40101 SET @OLD_CHARACTER_SET_RESULTS=@@CHARACTER_SET_RESULTS */;
/*!40101 SET @OLD_COLLATION_CONNECTION=@@COLLATION_CONNECTION */;
/*!40101 SET NAMES utf8mb4 */;
/*!40103 SET @OLD_TIME_ZONE=@@TIME_ZONE */;
/*!40103 SET TIME_ZONE='+00:00' */;
/*!40014 SET @OLD_UNIQUE_CHECKS=@@UNIQUE_CHECKS, UNIQUE_CHECKS=0 */;
/*!40014 SET @OLD_FOREIGN_KEY_CHECKS=@@FOREIGN_KEY_CHECKS, FOREIGN_KEY_CHECKS=0 */;
/*!40101 SET @OLD_SQL_MODE=@@SQL_MODE, SQL_MODE='NO_AUTO_VALUE_ON_ZERO' */;
/*M!100616 SET @OLD_NOTE_VERBOSITY=@@NOTE_VERBOSITY, NOTE_VERBOSITY=0 */;

--
-- Table structure for table `base_parameters`
--

DROP TABLE IF EXISTS `base_parameters`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8mb4 */;
CREATE TABLE `base_parameters` (
  `name` varchar(20) NOT NULL,
  `str_value` varchar(100) DEFAULT NULL,
  PRIMARY KEY (`name`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;
/*!40101 SET character_set_client = @saved_cs_client */;
INSERT INTO `base_parameters` (`name`, `str_value`) VALUES
  ('WorklogsApiUrl', 'https://worklogs.api.qs-it.ru'),
  ('WorklogsApiToken', NULL);

--
-- Table structure for table `users`
--

DROP TABLE IF EXISTS `users`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8mb4 */;
CREATE TABLE `users` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT,
  `name` varchar(45) NOT NULL,
  `login` varchar(45) NOT NULL,
  `deactivated` tinyint(1) NOT NULL DEFAULT 0,
  `email` varchar(60) DEFAULT NULL,
  `description` text DEFAULT NULL,
  `admin` tinyint(1) NOT NULL DEFAULT 0,
  PRIMARY KEY (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Table structure for table `divisions`
--

DROP TABLE IF EXISTS `divisions`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8mb4 */;
CREATE TABLE `divisions` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'Идентификатор',
  `name` varchar(255) NOT NULL COMMENT 'Название',
  `parent_division_id` int(10) unsigned DEFAULT NULL COMMENT 'Головной дивизион',
  `official_payroll_account_id` int(10) unsigned DEFAULT NULL,
  `unofficial_payroll_account_id` int(10) unsigned DEFAULT NULL,
  PRIMARY KEY (`id`),
  KEY `fk_divisions_parent_division_idx` (`parent_division_id`),
  CONSTRAINT `fk_divisions_parent_division` FOREIGN KEY (`parent_division_id`) REFERENCES `divisions` (`id`),
  CONSTRAINT `fk_divisions_official_payroll_account` FOREIGN KEY (`official_payroll_account_id`) REFERENCES `accounts` (`id`),
  CONSTRAINT `fk_divisions_unofficial_payroll_account` FOREIGN KEY (`unofficial_payroll_account_id`) REFERENCES `accounts` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci COMMENT='Дивизион';
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Table structure for table `employees`
--

DROP TABLE IF EXISTS `employees`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8mb4 */;
CREATE TABLE `employees` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'Идентификатор',
  `last_name` varchar(50) NOT NULL COMMENT 'Фамилия',
  `first_name` varchar(50) NOT NULL COMMENT 'Имя',
  `patronymic` varchar(50) DEFAULT NULL COMMENT 'Отчество',
  `division_id` int(10) unsigned NOT NULL COMMENT 'Подразделение',
  `time_tracking_user_id` int(10) unsigned DEFAULT NULL COMMENT 'ID пользователя в системе учёта трудозатрат',
  `salary` decimal(19,2) DEFAULT NULL COMMENT 'Месячный оклад',
  `official_salary` decimal(19,2) NOT NULL DEFAULT 0.00 COMMENT 'Официальный оклад до НДФЛ',
  `official_advance` decimal(19,2) NOT NULL DEFAULT 0.00,
  `unofficial_advance` decimal(19,2) NOT NULL DEFAULT 0.00,
  `payroll_mode` enum('Actual','DailyNorm','FixedSalary') NOT NULL COMMENT 'Способ расчёта зарплаты',
  `payroll_cost_allocation` enum('ByProjectHours','Division') NOT NULL DEFAULT 'ByProjectHours' COMMENT 'Отнесение зарплаты на затраты',
  `daily_norm_hours` decimal(19,2) DEFAULT NULL COMMENT 'Дневная норма в часах',
  `is_archived` tinyint(1) NOT NULL DEFAULT 0 COMMENT 'Архивный',
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_employees_time_tracking_user_id` (`time_tracking_user_id`),
  KEY `fk_employees_division_idx` (`division_id`),
  CONSTRAINT `fk_employees_division` FOREIGN KEY (`division_id`) REFERENCES `divisions` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci COMMENT='Сотрудники';
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Table structure for table `payroll_accruals`
--

DROP TABLE IF EXISTS `payroll_accruals`;
CREATE TABLE `payroll_accruals` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT,
  `employee_id` int(10) unsigned NOT NULL,
  `month` date NOT NULL,
  `salary` decimal(19,2) NOT NULL,
  `official_salary` decimal(19,2) NOT NULL DEFAULT 0.00 COMMENT 'Официальная часть до НДФЛ',
  `norm_minutes` int(11) NOT NULL,
  `payroll_minutes` int(11) NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_payroll_accruals_employee_month` (`employee_id`,`month`),
  CONSTRAINT `fk_payroll_accruals_employee` FOREIGN KEY (`employee_id`) REFERENCES `employees` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

--
-- Table structure for table `payroll_accrual_lines`
--

DROP TABLE IF EXISTS `payroll_accrual_lines`;
CREATE TABLE `payroll_accrual_lines` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT,
  `payroll_accrual_id` int(10) unsigned NOT NULL,
  `description` varchar(120) NOT NULL,
  `amount` decimal(19,2) NOT NULL,
  `kind` enum('Hourly','Worklogs','FixedSalary','Manual') NOT NULL,
  PRIMARY KEY (`id`),
  KEY `idx_payroll_accrual_lines_accrual` (`payroll_accrual_id`),
  CONSTRAINT `fk_payroll_accrual_lines_accrual` FOREIGN KEY (`payroll_accrual_id`) REFERENCES `payroll_accruals` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

--
-- Table structure for table `labor_plans`
--

DROP TABLE IF EXISTS `labor_plan_lines`;
DROP TABLE IF EXISTS `labor_plans`;
CREATE TABLE `labor_plans` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT,
  `employee_id` int(10) unsigned NOT NULL,
  `month` date NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_labor_plans_employee_month` (`employee_id`,`month`),
  CONSTRAINT `fk_labor_plans_employee` FOREIGN KEY (`employee_id`) REFERENCES `employees` (`id`),
  CONSTRAINT `ck_labor_plans_month` CHECK (dayofmonth(`month`) = 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

--
-- Table structure for table `labor_plan_lines`
--

CREATE TABLE `labor_plan_lines` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT,
  `labor_plan_id` int(10) unsigned NOT NULL,
  `project_id` int(10) unsigned NOT NULL,
  `minutes` int(11) NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_labor_plan_lines_plan_project` (`labor_plan_id`,`project_id`),
  KEY `idx_labor_plan_lines_project` (`project_id`),
  CONSTRAINT `fk_labor_plan_lines_plan` FOREIGN KEY (`labor_plan_id`) REFERENCES `labor_plans` (`id`),
  CONSTRAINT `fk_labor_plan_lines_project` FOREIGN KEY (`project_id`) REFERENCES `projects` (`id`),
  CONSTRAINT `ck_labor_plan_lines_minutes` CHECK (`minutes` > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

--
-- Table structure for table `timesheet_entries`
--

DROP TABLE IF EXISTS `timesheet_entries`;
CREATE TABLE `timesheet_entries` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT,
  `employee_id` int(10) unsigned NOT NULL,
  `date` date NOT NULL,
  `minutes` int(11) NOT NULL,
  `source` enum('Manual','Worklogs') NOT NULL,
  `project_id` int(10) unsigned DEFAULT NULL,
  PRIMARY KEY (`id`),
  KEY `idx_timesheet_entries_employee_date` (`employee_id`,`date`),
  KEY `idx_timesheet_entries_date` (`date`),
  CONSTRAINT `fk_timesheet_entries_employee` FOREIGN KEY (`employee_id`) REFERENCES `employees` (`id`),
  CONSTRAINT `fk_timesheet_entries_project` FOREIGN KEY (`project_id`) REFERENCES `projects` (`id`),
  CONSTRAINT `ck_timesheet_entries_minutes` CHECK (`minutes` >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

--
-- Table structure for table `timesheet_events`
--

DROP TABLE IF EXISTS `timesheet_events`;
CREATE TABLE `timesheet_events` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT,
  `employee_id` int(10) unsigned NOT NULL,
  `start_date` date NOT NULL,
  `end_date` date NOT NULL,
  `kind` enum('AnnualLeave','UnpaidLeave','StudyLeave','Absence','SickLeave','DayOff') NOT NULL,
  PRIMARY KEY (`id`),
  KEY `idx_timesheet_events_employee_dates` (`employee_id`,`start_date`,`end_date`),
  CONSTRAINT `fk_timesheet_events_employee` FOREIGN KEY (`employee_id`) REFERENCES `employees` (`id`),
  CONSTRAINT `ck_timesheet_events_period` CHECK (`start_date` <= `end_date`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

--
-- Table structure for table `timesheet_calendar_days`
--

DROP TABLE IF EXISTS `timesheet_calendar_days`;
CREATE TABLE `timesheet_calendar_days` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT,
  `date` date NOT NULL,
  `day_type` enum('DayOff','Holiday','Working','Shortened') NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_timesheet_calendar_days_date` (`date`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

--
-- Table structure for table `accounts`
--

DROP TABLE IF EXISTS `accounts`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8mb4 */;
CREATE TABLE `accounts` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'Идентификатор',
  `name` varchar(255) NOT NULL COMMENT 'Название',
  `tax_regime` enum('vat','entrepreneur','cash') NOT NULL COMMENT 'Налоговый режим: НДС, ИП, наличка',
  PRIMARY KEY (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci COMMENT='Счет';
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Table structure for table `projects`
--

DROP TABLE IF EXISTS `projects`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8mb4 */;
CREATE TABLE `projects` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'Идентификатор',
  `name` varchar(255) NOT NULL COMMENT 'Название',
  `division_id` int(10) unsigned NOT NULL COMMENT 'Дивизион',
  `parent_project_id` int(10) unsigned DEFAULT NULL COMMENT 'Родительский проект',
  `kind` enum('Commercial','Internal') NOT NULL DEFAULT 'Commercial',
  `cost_allocation_division_id` int(10) unsigned DEFAULT NULL COMMENT 'Подразделение, на которое относятся расходы',
  `is_archived` tinyint(1) NOT NULL DEFAULT 0 COMMENT 'Архивный',
  PRIMARY KEY (`id`),
  KEY `fk_projects_division_idx` (`division_id`),
  KEY `fk_projects_parent_project_idx` (`parent_project_id`),
  KEY `fk_projects_cost_allocation_division` (`cost_allocation_division_id`),
  CONSTRAINT `fk_projects_division` FOREIGN KEY (`division_id`) REFERENCES `divisions` (`id`),
  CONSTRAINT `fk_projects_parent_project` FOREIGN KEY (`parent_project_id`) REFERENCES `projects` (`id`),
  CONSTRAINT `fk_projects_cost_allocation_division` FOREIGN KEY (`cost_allocation_division_id`) REFERENCES `divisions` (`id`),
  CONSTRAINT `ck_projects_kind_cost_allocation` CHECK (
    (`kind` = 'Commercial' AND `cost_allocation_division_id` IS NULL)
    OR (`kind` = 'Internal' AND `cost_allocation_division_id` IS NOT NULL)
  )
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci COMMENT='Проект';
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Table structure for table `income_articles`
--

DROP TABLE IF EXISTS `income_articles`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8mb4 */;
CREATE TABLE `income_articles` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'Идентификатор',
  `name` varchar(255) NOT NULL COMMENT 'Название',
  `without_vat` tinyint(1) NOT NULL DEFAULT 0 COMMENT 'Без НДС',
  PRIMARY KEY (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci COMMENT='Статья дохода';
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Table structure for table `expense_articles`
--

DROP TABLE IF EXISTS `expense_articles`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8mb4 */;
CREATE TABLE `expense_articles` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'Идентификатор',
  `name` varchar(255) NOT NULL COMMENT 'Название',
  `without_vat` tinyint(1) NOT NULL DEFAULT 0 COMMENT 'Без НДС',
  PRIMARY KEY (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci COMMENT='Статья расхода';
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Table structure for table `planned_incomes`
--

DROP TABLE IF EXISTS `planned_incomes`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8mb4 */;
CREATE TABLE `planned_incomes` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'Идентификатор',
  `date` date NOT NULL COMMENT 'Дата (важен месяц)',
  `purpose` text NOT NULL COMMENT 'Назначение',
  `cost` decimal(19,2) NOT NULL COMMENT 'Сумма',
  `vat` decimal(19,2) NOT NULL DEFAULT 0.00 COMMENT 'Сумма НДС',
  `account_id` int(10) unsigned NOT NULL COMMENT 'Счет',
  `division_id` int(10) unsigned NOT NULL COMMENT 'Дивизион',
  `project_id` int(10) unsigned DEFAULT NULL COMMENT 'Проект',
  `income_article_id` int(10) unsigned NOT NULL COMMENT 'Статья дохода',
  `accrual_template_id` int(10) unsigned DEFAULT NULL COMMENT 'Шаблон начисления',
  PRIMARY KEY (`id`),
  KEY `fk_planned_incomes_account_idx` (`account_id`),
  KEY `fk_planned_incomes_division_idx` (`division_id`),
  KEY `fk_planned_incomes_project_idx` (`project_id`),
  KEY `fk_planned_incomes_income_article_idx` (`income_article_id`),
  KEY `fk_planned_incomes_accrual_template_idx` (`accrual_template_id`),
  CONSTRAINT `fk_planned_incomes_account` FOREIGN KEY (`account_id`) REFERENCES `accounts` (`id`),
  CONSTRAINT `fk_planned_incomes_division` FOREIGN KEY (`division_id`) REFERENCES `divisions` (`id`),
  CONSTRAINT `fk_planned_incomes_project` FOREIGN KEY (`project_id`) REFERENCES `projects` (`id`),
  CONSTRAINT `fk_planned_incomes_income_article` FOREIGN KEY (`income_article_id`) REFERENCES `income_articles` (`id`),
  CONSTRAINT `fk_planned_incomes_accrual_template` FOREIGN KEY (`accrual_template_id`) REFERENCES `accrual_templates` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci COMMENT='План - приход';
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Table structure for table `actual_incomes`
--

DROP TABLE IF EXISTS `actual_incomes`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8mb4 */;
CREATE TABLE `actual_incomes` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'Идентификатор',
  `date` date NOT NULL COMMENT 'Дата',
  `purpose` text NOT NULL COMMENT 'Назначение',
  `cost` decimal(19,2) NOT NULL COMMENT 'Сумма',
  `vat` decimal(19,2) NOT NULL DEFAULT 0.00 COMMENT 'Сумма НДС',
  `account_id` int(10) unsigned NOT NULL COMMENT 'Счет',
  `division_id` int(10) unsigned NOT NULL COMMENT 'Дивизион',
  `project_id` int(10) unsigned DEFAULT NULL COMMENT 'Проект',
  `income_article_id` int(10) unsigned NOT NULL COMMENT 'Статья дохода',
  `planned_income_id` int(10) unsigned DEFAULT NULL COMMENT 'Ссылка на план',
  PRIMARY KEY (`id`),
  KEY `fk_actual_incomes_account_idx` (`account_id`),
  KEY `fk_actual_incomes_division_idx` (`division_id`),
  KEY `fk_actual_incomes_project_idx` (`project_id`),
  KEY `fk_actual_incomes_income_article_idx` (`income_article_id`),
  KEY `fk_actual_incomes_planned_income_idx` (`planned_income_id`),
  CONSTRAINT `fk_actual_incomes_account` FOREIGN KEY (`account_id`) REFERENCES `accounts` (`id`),
  CONSTRAINT `fk_actual_incomes_division` FOREIGN KEY (`division_id`) REFERENCES `divisions` (`id`),
  CONSTRAINT `fk_actual_incomes_project` FOREIGN KEY (`project_id`) REFERENCES `projects` (`id`),
  CONSTRAINT `fk_actual_incomes_income_article` FOREIGN KEY (`income_article_id`) REFERENCES `income_articles` (`id`),
  CONSTRAINT `fk_actual_incomes_planned_income` FOREIGN KEY (`planned_income_id`) REFERENCES `planned_incomes` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci COMMENT='Факт - приход';
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Table structure for table `planned_expenses`
--

DROP TABLE IF EXISTS `planned_expenses`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8mb4 */;
CREATE TABLE `planned_expenses` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'Идентификатор',
  `date` date NOT NULL COMMENT 'Дата',
  `recognition_start_month` date DEFAULT NULL COMMENT 'Месяц начала учёта',
  `recognition_end_month` date DEFAULT NULL COMMENT 'Месяц окончания учёта',
  `purpose` text NOT NULL COMMENT 'Назначение',
  `cost` decimal(19,2) NOT NULL COMMENT 'Сумма',
  `vat` decimal(19,2) NOT NULL DEFAULT 0.00 COMMENT 'Сумма НДС',
  `account_id` int(10) unsigned NOT NULL COMMENT 'Счет',
  `division_id` int(10) unsigned NOT NULL COMMENT 'Дивизион',
  `project_id` int(10) unsigned DEFAULT NULL COMMENT 'Проект',
  `expense_article_id` int(10) unsigned NOT NULL COMMENT 'Статья расхода',
  `payment_template_id` int(10) unsigned DEFAULT NULL COMMENT 'Шаблон платежа',
  PRIMARY KEY (`id`),
  KEY `fk_planned_expenses_account_idx` (`account_id`),
  KEY `fk_planned_expenses_division_idx` (`division_id`),
  KEY `fk_planned_expenses_project_idx` (`project_id`),
  KEY `fk_planned_expenses_expense_article_idx` (`expense_article_id`),
  KEY `fk_planned_expenses_payment_template_idx` (`payment_template_id`),
  CONSTRAINT `fk_planned_expenses_account` FOREIGN KEY (`account_id`) REFERENCES `accounts` (`id`),
  CONSTRAINT `fk_planned_expenses_division` FOREIGN KEY (`division_id`) REFERENCES `divisions` (`id`),
  CONSTRAINT `fk_planned_expenses_project` FOREIGN KEY (`project_id`) REFERENCES `projects` (`id`),
  CONSTRAINT `fk_planned_expenses_expense_article` FOREIGN KEY (`expense_article_id`) REFERENCES `expense_articles` (`id`),
  CONSTRAINT `fk_planned_expenses_payment_template` FOREIGN KEY (`payment_template_id`) REFERENCES `payment_templates` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci COMMENT='План - расход';
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Table structure for table `actual_expenses`
--

DROP TABLE IF EXISTS `actual_expenses`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8mb4 */;
CREATE TABLE `actual_expenses` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'Идентификатор',
  `date` date NOT NULL COMMENT 'Дата',
  `recognition_start_month` date DEFAULT NULL COMMENT 'Месяц начала учёта',
  `recognition_end_month` date DEFAULT NULL COMMENT 'Месяц окончания учёта',
  `purpose` text NOT NULL COMMENT 'Назначение',
  `cost` decimal(19,2) NOT NULL COMMENT 'Сумма',
  `vat` decimal(19,2) NOT NULL DEFAULT 0.00 COMMENT 'Сумма НДС',
  `account_id` int(10) unsigned NOT NULL COMMENT 'Счет',
  `division_id` int(10) unsigned NOT NULL COMMENT 'Дивизион',
  `project_id` int(10) unsigned DEFAULT NULL COMMENT 'Проект',
  `expense_article_id` int(10) unsigned NOT NULL COMMENT 'Статья расхода',
  `planned_expense_id` int(10) unsigned DEFAULT NULL COMMENT 'Ссылка на план',
  `payroll_accrual_id` int(10) unsigned DEFAULT NULL COMMENT 'Начисление зарплаты',
  `payroll_payment_kind` enum('OfficialAdvance','UnofficialAdvance','OfficialSalary','UnofficialSalary','Offset','InsuranceContributions') DEFAULT NULL,
  `withheld_income_tax` decimal(19,2) DEFAULT NULL COMMENT 'Удержанный НДФЛ',
  PRIMARY KEY (`id`),
  KEY `fk_actual_expenses_account_idx` (`account_id`),
  KEY `fk_actual_expenses_division_idx` (`division_id`),
  KEY `fk_actual_expenses_project_idx` (`project_id`),
  KEY `fk_actual_expenses_expense_article_idx` (`expense_article_id`),
  KEY `fk_actual_expenses_planned_expense_idx` (`planned_expense_id`),
  CONSTRAINT `fk_actual_expenses_account` FOREIGN KEY (`account_id`) REFERENCES `accounts` (`id`),
  CONSTRAINT `fk_actual_expenses_division` FOREIGN KEY (`division_id`) REFERENCES `divisions` (`id`),
  CONSTRAINT `fk_actual_expenses_project` FOREIGN KEY (`project_id`) REFERENCES `projects` (`id`),
  CONSTRAINT `fk_actual_expenses_expense_article` FOREIGN KEY (`expense_article_id`) REFERENCES `expense_articles` (`id`),
  KEY `idx_actual_expenses_payroll_accrual` (`payroll_accrual_id`),
  CONSTRAINT `fk_actual_expenses_planned_expense` FOREIGN KEY (`planned_expense_id`) REFERENCES `planned_expenses` (`id`),
  CONSTRAINT `fk_actual_expenses_payroll_accrual` FOREIGN KEY (`payroll_accrual_id`) REFERENCES `payroll_accruals` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci COMMENT='Факт - расход';
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Table structure for table `actual_transfers`
--

DROP TABLE IF EXISTS `actual_transfers`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8mb4 */;
CREATE TABLE `actual_transfers` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'Идентификатор',
  `date` date NOT NULL COMMENT 'Дата',
  `purpose` text NOT NULL COMMENT 'Назначение',
  `cost` decimal(19,2) NOT NULL COMMENT 'Сумма',
  `from_account_id` int(10) unsigned NOT NULL COMMENT 'Со счёта',
  `to_account_id` int(10) unsigned NOT NULL COMMENT 'На счёт',
  `is_loan` tinyint(1) NOT NULL DEFAULT 0 COMMENT 'В долг',
  PRIMARY KEY (`id`),
  KEY `fk_actual_transfers_from_account_idx` (`from_account_id`),
  KEY `fk_actual_transfers_to_account_idx` (`to_account_id`),
  CONSTRAINT `fk_actual_transfers_from_account` FOREIGN KEY (`from_account_id`) REFERENCES `accounts` (`id`),
  CONSTRAINT `fk_actual_transfers_to_account` FOREIGN KEY (`to_account_id`) REFERENCES `accounts` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci COMMENT='Факт - перевод между счетами';
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Table structure for table `accrual_templates`
--

DROP TABLE IF EXISTS `accrual_templates`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8mb4 */;
CREATE TABLE `accrual_templates` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'Идентификатор',
  `purpose` text NOT NULL COMMENT 'Назначение',
  `cost` decimal(19,2) NOT NULL COMMENT 'Сумма',
  `vat` decimal(19,2) NOT NULL DEFAULT 0.00 COMMENT 'Сумма НДС',
  `account_id` int(10) unsigned NOT NULL COMMENT 'Счет',
  `division_id` int(10) unsigned NOT NULL COMMENT 'Дивизион',
  `project_id` int(10) unsigned DEFAULT NULL COMMENT 'Проект',
  `income_article_id` int(10) unsigned NOT NULL COMMENT 'Статья дохода',
  `day_of_month` int(11) NOT NULL DEFAULT 1 COMMENT 'День месяца для плана',
  `is_disabled` tinyint(1) NOT NULL DEFAULT 0 COMMENT 'Отключён',
  PRIMARY KEY (`id`),
  KEY `fk_accrual_templates_account_idx` (`account_id`),
  KEY `fk_accrual_templates_division_idx` (`division_id`),
  KEY `fk_accrual_templates_project_idx` (`project_id`),
  KEY `fk_accrual_templates_income_article_idx` (`income_article_id`),
  CONSTRAINT `fk_accrual_templates_account` FOREIGN KEY (`account_id`) REFERENCES `accounts` (`id`),
  CONSTRAINT `fk_accrual_templates_division` FOREIGN KEY (`division_id`) REFERENCES `divisions` (`id`),
  CONSTRAINT `fk_accrual_templates_project` FOREIGN KEY (`project_id`) REFERENCES `projects` (`id`),
  CONSTRAINT `fk_accrual_templates_income_article` FOREIGN KEY (`income_article_id`) REFERENCES `income_articles` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci COMMENT='Шаблон начисления';
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Table structure for table `payment_templates`
--

DROP TABLE IF EXISTS `payment_templates`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8mb4 */;
CREATE TABLE `payment_templates` (
  `id` int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'Идентификатор',
  `purpose` text NOT NULL COMMENT 'Назначение',
  `cost` decimal(19,2) NOT NULL COMMENT 'Сумма',
  `vat` decimal(19,2) NOT NULL DEFAULT 0.00 COMMENT 'Сумма НДС',
  `account_id` int(10) unsigned NOT NULL COMMENT 'Счет',
  `division_id` int(10) unsigned NOT NULL COMMENT 'Дивизион',
  `project_id` int(10) unsigned DEFAULT NULL COMMENT 'Проект',
  `expense_article_id` int(10) unsigned NOT NULL COMMENT 'Статья расхода',
  `day_of_month` int(11) NOT NULL DEFAULT 1 COMMENT 'День месяца для плана',
  `is_disabled` tinyint(1) NOT NULL DEFAULT 0 COMMENT 'Отключён',
  PRIMARY KEY (`id`),
  KEY `fk_payment_templates_account_idx` (`account_id`),
  KEY `fk_payment_templates_division_idx` (`division_id`),
  KEY `fk_payment_templates_project_idx` (`project_id`),
  KEY `fk_payment_templates_expense_article_idx` (`expense_article_id`),
  CONSTRAINT `fk_payment_templates_account` FOREIGN KEY (`account_id`) REFERENCES `accounts` (`id`),
  CONSTRAINT `fk_payment_templates_division` FOREIGN KEY (`division_id`) REFERENCES `divisions` (`id`),
  CONSTRAINT `fk_payment_templates_project` FOREIGN KEY (`project_id`) REFERENCES `projects` (`id`),
  CONSTRAINT `fk_payment_templates_expense_article` FOREIGN KEY (`expense_article_id`) REFERENCES `expense_articles` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci COMMENT='Шаблон платежей';
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40103 SET TIME_ZONE=@OLD_TIME_ZONE */;

/*!40101 SET SQL_MODE=@OLD_SQL_MODE */;
/*!40014 SET FOREIGN_KEY_CHECKS=@OLD_FOREIGN_KEY_CHECKS */;
/*!40014 SET UNIQUE_CHECKS=@OLD_UNIQUE_CHECKS */;
/*!40101 SET CHARACTER_SET_CLIENT=@OLD_CHARACTER_SET_CLIENT */;
/*!40101 SET CHARACTER_SET_RESULTS=@OLD_CHARACTER_SET_RESULTS */;
/*!40101 SET COLLATION_CONNECTION=@OLD_COLLATION_CONNECTION */;
/*M!100616 SET NOTE_VERBOSITY=@OLD_NOTE_VERBOSITY */;

-- Dump completed
